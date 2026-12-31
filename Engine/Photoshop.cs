namespace CanIDelete;

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;

internal static class Photoshop
{
    private const long MaxMeta = 64L * 1024 * 1024;

    // Heurístico: solo analiza metadatos; descriptores no estándar o cifrados pueden no detectarse.
    public static IEnumerable<string> Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var br = new BinaryReader(fs);
        if (fs.Length < 26) throw new InvalidDataException("Archivo PSD/PSB demasiado corto.");
        if (U32(br) != 0x38425053) throw new InvalidDataException("Firma 8BPS no válida.");
        ushort ver = U16(br);
        if (ver != 1 && ver != 2) throw new InvalidDataException("Versión PSD/PSB no admitida.");
        bool psb = ver == 2;
        fs.Seek(20, SeekOrigin.Current); // reservado, canales, alto, ancho, profundidad, modo
        long len = U32(br);
        Skip(fs, len); // datos de color
        long resLen = U32(br);
        long resEnd = Check(fs, resLen);
        long budget = MaxMeta;
        if (resLen > MaxMeta) throw new InvalidDataException("Recursos PSD superiores a 64 MiB.");
        while (fs.Position + 12 <= resEnd)
        {
            if (U32(br) != 0x3842494D) throw new InvalidDataException("Firma de recurso 8BIM no válida.");
            ushort id = U16(br);
            int nameLen = br.ReadByte();
            Skip(fs, ((nameLen + 1 + 1) & ~1) - 1);
            long size = U32(br);
            long next = Check(fs, size);
            if (next > resEnd) throw new InvalidDataException("Longitud de recurso no válida.");
            if (id == 1060) { budget -= size; ParseXmp(br.ReadBytes((int)size), found); }
            fs.Position = Math.Min(resEnd, next + (size & 1));
        }
        fs.Position = resEnd;
        long layerLen = psb ? (long)U64(br) : U32(br);
        long layerEnd = Check(fs, layerLen);
        if (layerLen == 0) return found;
        // Salta la sección de capas (incluye los píxeles) y la máscara global.
        Skip(fs, psb ? checked((long)U64(br)) : U32(br));
        if (fs.Position == layerEnd) return found;
        Skip(fs, U32(br));
        if (fs.Position > layerEnd) throw new InvalidDataException("Cabecera de capas no válida.");
        while (fs.Position + 12 <= layerEnd)
        {
            uint sig = U32(br);
            if (sig != 0x3842494D && sig != 0x38423634) throw new InvalidDataException("Bloque adicional de Photoshop desconocido.");
            string key = Encoding.ASCII.GetString(br.ReadBytes(4));
            bool big = psb && (sig == 0x38423634 || key is "LMsk" or "Lr16" or "Lr32" or "Layr" or "Mt16" or "Mt32" or "Mtrn" or "Alph" or "FMsk" or "lnk2" or "FEid" or "FXid" or "PxSD" or "lnkE");
            long size = big ? checked((long)U64(br)) : U32(br);
            long next = Check(fs, size);
            if (next > layerEnd) throw new InvalidDataException("Bloque adicional truncado.");
            if (key == "lnkE")
            {
                if ((budget -= size) < 0) throw new InvalidDataException("Metadatos PSD superiores a 64 MiB.");
                ScanLinked(br.ReadBytes((int)size), found);
            }
            fs.Position = Math.Min(layerEnd, next + ((4 - size % 4) % 4));
        }
        return found;
    }

    private static void ScanLinked(byte[] d, HashSet<string> found)
    {
        // Heurística: busca claves conocidas y toma el TEXT UTF-16BE siguiente (longitud en caracteres).
        foreach (var key in new[] { "fullPath", "relPath" })
        {
            var k = Encoding.ASCII.GetBytes(key);
            for (int i = 0; i + k.Length + 8 <= d.Length; i++)
            {
                if (!d.AsSpan(i, k.Length).SequenceEqual(k)) continue;
                int p = i + k.Length;
                if (d[p] != 'T' || d[p + 1] != 'E' || d[p + 2] != 'X' || d[p + 3] != 'T') continue;
                long chars = (d[p + 4] << 24) | (d[p + 5] << 16) | (d[p + 6] << 8) | d[p + 7];
                p += 8;
                if (chars <= 0 || p + chars * 2 > d.Length) continue;
                var s = Encoding.BigEndianUnicode.GetString(d, p, (int)chars * 2).TrimEnd('\0');
                if (s.Length > 0) found.Add(s);
            }
        }
    }

    private static void ParseXmp(byte[] xml, HashSet<string> found)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxMeta };
        try
        {
            using var r = XmlReader.Create(new MemoryStream(xml), settings);
            bool inPath = false;
            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.Element)
                {
                    inPath = r.LocalName == "filePath" && !r.IsEmptyElement;
                    if (r.MoveToFirstAttribute())
                    {
                        do { if (r.LocalName == "filePath") found.Add(r.Value); } while (r.MoveToNextAttribute());
                        r.MoveToElement();
                    }
                }
                else if (r.NodeType == XmlNodeType.EndElement) inPath = false;
                else if (inPath && r.NodeType is XmlNodeType.Text or XmlNodeType.CDATA) found.Add(r.Value);
            }
        }
        catch (XmlException ex) { throw new InvalidDataException("XMP no válido en el recurso 1060.", ex); }
    }

    private static long Check(FileStream fs, long len)
    {
        if (len < 0 || len > fs.Length - fs.Position) throw new InvalidDataException("Sección PSD/PSB fuera de los límites del archivo.");
        return fs.Position + len;
    }

    private static void Skip(FileStream fs, long len) => fs.Position = Check(fs, len);

    private static ushort U16(BinaryReader r) => (ushort)((r.ReadByte() << 8) | r.ReadByte());
    private static uint U32(BinaryReader r) => (uint)((r.ReadByte() << 24) | (r.ReadByte() << 16) | (r.ReadByte() << 8) | r.ReadByte());
    private static ulong U64(BinaryReader r) => ((ulong)U32(r) << 32) | U32(r);
}
