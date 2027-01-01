using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using static System.Buffers.Binary.BinaryPrimitives;

namespace CanIDelete;

// Open only the named raw stream in structured storage. Never instantiate an embedded object.
// Partial readers for Word fields, BIFF8 HLink file monikers, and PowerPoint ExHyperlinkContainer.
internal static class LegacyOffice
{
    [ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IStorage
    {
        void CreateStream([MarshalAs(UnmanagedType.LPWStr)] string name, uint mode, uint reserved1, uint reserved2, out IStream stream);
        void OpenStream([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr reserved1, uint mode, uint reserved2, out IStream stream);
    }
    [DllImport("ole32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, PreserveSig=false)]
    static extern void StgOpenStorage(string path, IntPtr priority, uint mode, IntPtr exclude, uint reserved, out IStorage storage);

    const int Limit = 32 * 1024 * 1024;
    static byte[] ReadStream(string path,string name)
    {
        if (new FileInfo(path).Length > 256L * 1024 * 1024) throw new InvalidDataException("Archivo OLE superior a 256 MiB.");
        StgOpenStorage(path, IntPtr.Zero,0x20,IntPtr.Zero,0,out var storage); // READ | SHARE_DENY_WRITE
        try
        {
            storage.OpenStream(name,IntPtr.Zero,0x10,0,out var stream);
            try
            {
                stream.Stat(out var stat,1);
                if (stat.cbSize < 8 || stat.cbSize > Limit) throw new InvalidDataException("Flujo de Office vacío o superior a 32 MiB.");
                byte[] data = new byte[(int)stat.cbSize];
                IntPtr n = Marshal.AllocHGlobal(4);
                try
                {
                    Marshal.WriteInt32(n,0);
                    stream.Read(data,data.Length,n);
                    if (Marshal.ReadInt32(n) != data.Length) throw new EndOfStreamException();
                    return data;
                }
                finally { Marshal.FreeHGlobal(n); }
            }
            finally { Marshal.ReleaseComObject(stream); }
        }
        finally { Marshal.ReleaseComObject(storage); }
    }

    internal static IEnumerable<string> Read(string path,string ext,CancellationToken token)
    {
        string name = ext switch { ".doc" or ".dot" => "WordDocument", ".xls" or ".xlt" or ".xla" => "Workbook", _ => "PowerPoint Document" };
        byte[] bytes;
        try { bytes = ReadStream(path,name); }
        catch (COMException e) { throw new InvalidDataException("No se pudo leer el documento binario de Office. Comprueba el formato y el cifrado.",e); }
        token.ThrowIfCancellationRequested();
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string value)
        {
            if (StructuredReaders.Local(value.TrimEnd('\0')) is string link) found.Add(link);
            if (found.Count > 10000) throw new InvalidDataException("Demasiados enlaces de Office.");
        }
        if (name == "WordDocument")
        {
            if (bytes.Length < 32 || U16(bytes,0) != 0xa5ec || (U16(bytes,10) & 0x0100) != 0)
                throw new InvalidDataException("Se requiere Word binario sin cifrar.");
            int start = I32(bytes,24), end = I32(bytes,28);
            if (start < 32 || start > end || end > bytes.Length) throw new InvalidDataException("Rango de texto de Word inválido.");
            void Fields(string s)
            {
                foreach (Match m in WordField.Matches(s))
                {
                    token.ThrowIfCancellationRequested();
                    Add(m.Groups[1].Value.Replace(@"\\",@"\"));
                }
            }
            Fields(Encoding.Latin1.GetString(bytes,start,end-start));
            Fields(Encoding.Unicode.GetString(bytes,start,end-start));
            if (end > start) Fields(Encoding.Unicode.GetString(bytes,start+1,end-start-1));
        }
        else if (name == "Workbook") Excel(bytes,Add,token);
        else Presentation(bytes,0,bytes.Length,0,false,Add,token);
        return found;
    }
    private static readonly Regex WordField = new(@"\x13\s*(?:HYPERLINK|INCLUDEPICTURE|INCLUDETEXT)\s+""([^""\r\n\x00-\x1F]+)""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,TimeSpan.FromSeconds(2));
    private static int U16(byte[] b,int offset) => ReadUInt16LittleEndian(b.AsSpan(offset));
    private static int I32(byte[] b,int offset) => ReadInt32LittleEndian(b.AsSpan(offset));
    private static readonly byte[] FileMoniker = new Guid("00000303-0000-0000-c000-000000000046").ToByteArray();
    private static readonly byte[] UrlMoniker = new Guid("79eac9e0-baf9-11ce-8c82-00aa004ba90b").ToByteArray();

    static void Excel(byte[] b,Action<string> add,CancellationToken token)
    {
        if (U16(b,0) != 0x0809) throw new InvalidDataException("Solo se admite Excel BIFF8.");
        for (int i = 0; i <= b.Length-4;)
        {
            token.ThrowIfCancellationRequested();
            int code = U16(b,i), end = i + 4 + U16(b,i+2);
            i += 4;
            if (end > b.Length) throw new InvalidDataException("Registro de Excel incompleto.");
            if (code == 0x2f) throw new InvalidDataException("Libro de Excel cifrado.");
            if (code == 0x01b8 && end-i >= 48)
            {
                // ref8, CLSID, stream version and flags, then optional strings and the moniker.
                int flags = I32(b,i+28), pos = i + 32;
                if ((flags & 1) != 0)
                {
                    if ((flags & 0x10) != 0) pos = SkipString(b,pos,end);
                    if ((flags & 0x80) != 0) pos = SkipString(b,pos,end);
                    if ((flags & 0x100) != 0)
                    {
                        int finish = SkipString(b,pos,end);
                        if (finish > pos+4 && finish <= end) add(Encoding.Unicode.GetString(b,pos+4,finish-pos-4));
                    }
                    else if (pos <= end-22 && b.AsSpan(pos,16).SequenceEqual(FileMoniker))
                    {
                        int up = U16(b,pos+16), size = I32(b,pos+18);
                        pos += 22;
                        if (size > 0 && size <= end-pos && size <= 32767 && up < 128)
                        {
                            string target = Encoding.Latin1.GetString(b,pos,size).TrimEnd('\0');
                            int unicode = pos+size+24;
                            if (unicode <= end-10 && I32(b,unicode) > 6)
                            {
                                int length = I32(b,unicode+4);
                                if (length > 0 && length%2 == 0 && length <= end-unicode-10)
                                    target = Encoding.Unicode.GetString(b,unicode+10,length);
                            }
                            if (!Path.IsPathRooted(target) && !target.StartsWith("..")) target = string.Concat(System.Linq.Enumerable.Repeat(@"..\",up)) + target;
                            add(target);
                        }
                    }
                    else if (pos <= end-20 && b.AsSpan(pos,16).SequenceEqual(UrlMoniker))
                    {
                        int n=I32(b,pos+16);
                        if (n > 0 && n <= end-pos-20) add(Encoding.Unicode.GetString(b,pos+20,n).Split('\0')[0]);
                    }
                }
            }
            i=end;
        }
    }

    static int SkipString(byte[] b,int pos,int end)
    {
        if (pos > end-4) return end+1;
        int count=I32(b,pos);
        return count < 0 || count > (end-pos-4)/2 ? end+1 : pos+4+count*2;
    }

    static void Presentation(byte[] b,int pos,int end,int depth,bool hyperlink,Action<string> add,CancellationToken token)
    {
        if (depth > 48) throw new InvalidDataException("Demasiados niveles de PowerPoint.");
        while (pos <= end-8)
        {
            token.ThrowIfCancellationRequested();
            int flags = U16(b,pos), type = U16(b,pos+2), size = I32(b,pos+4);
            pos += 8;
            if (size < 0 || size > end-pos) throw new InvalidDataException("Registro de PowerPoint incompleto.");
            if ((flags & 15) == 15) Presentation(b,pos,pos+size,depth+1,type == 0x0fd7,add,token);
            else if (hyperlink && type == 0x0fba && (flags >> 4) == 1 && size <= 65534 && size % 2 == 0)
                add(Encoding.Unicode.GetString(b,pos,size));
            pos += size;
        }
    }
}
