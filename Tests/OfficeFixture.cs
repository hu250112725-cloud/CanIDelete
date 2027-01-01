using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using CanIDelete;

internal static class OfficeFixture
{
    [DllImport("ole32.dll", CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
    static extern void StgCreateDocfile(string path,uint mode,uint reserved,out LegacyOffice.IStorage storage);

    public static void Make(string path,string ext,string target)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        string streamName;
        if (ext is ".doc" or ".dot")
        {
            streamName="WordDocument";
            byte[] field = (ext == ".doc" ? Encoding.Unicode : Encoding.ASCII).GetBytes("\x13 HYPERLINK \"" + target + "\" \x14Texto\x15");
            writer.Write((ushort)0xa5ec);
            writer.Write((ushort)0xc1);
            data.Position=24;
            writer.Write(512);
            writer.Write(512+field.Length);
            data.Position=512;
            writer.Write(field);
        }
        else if (ext is ".xls" or ".xlt" or ".xla")
        {
            streamName="Workbook";
            writer.Write((ushort)0x809);
            writer.Write((ushort)16);
            writer.Write((ushort)0x600);
            writer.Write((ushort)0x10);
            writer.Write(new byte[12]);
            byte[] file = Encoding.ASCII.GetBytes(target + "\0");
            writer.Write((ushort)0x01b8);
            writer.Write((ushort)(32+22+file.Length+28));
            writer.Write(new byte[8]);
            writer.Write(new Guid("79eac9d0-baf9-11ce-8c82-00aa004ba90b").ToByteArray());
            writer.Write(2);
            writer.Write(1);
            writer.Write(new Guid("00000303-0000-0000-c000-000000000046").ToByteArray());
            writer.Write((ushort)0);
            writer.Write(file.Length);
            writer.Write(file);
            writer.Write((ushort)0xffff);
            writer.Write((ushort)0xdead);
            writer.Write(new byte[24]);
            writer.Write((ushort)10);
            writer.Write((ushort)0);
        }
        else
        {
            streamName="PowerPoint Document";
            byte[] value=Encoding.Unicode.GetBytes(target);
            void Record(ushort flags,ushort type,int length) { writer.Write(flags); writer.Write(type); writer.Write(length); }
            Record(15,0x3e8,28+value.Length);
            Record(15,0xfd7,20+value.Length);
            Record(0,0xfd3,4);
            writer.Write(1);
            Record(16,0xfba,value.Length);
            writer.Write(value);
        }
        StgCreateDocfile(path,0x12,0,out var container);
        try
        {
            container.CreateStream(streamName,0x12,0,0,out var stream);
            try { stream.Write(data.ToArray(),(int)data.Length,IntPtr.Zero); stream.Commit(0); }
            finally { Marshal.ReleaseComObject(stream); }
        }
        finally { Marshal.ReleaseComObject(container); }
    }
}
