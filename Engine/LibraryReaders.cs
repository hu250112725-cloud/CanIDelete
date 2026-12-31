namespace CanIDelete;

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

internal static class LibraryReaders
{
    private const int Max = 16 * 1024 * 1024;
    private static readonly char[] Sep = { '/', '\\' };
    private static readonly HashSet<string> Exts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cue", ".ffconcat", ".asx", ".wax", ".wvx", ".smil", ".smi", ".b4s", ".aup", ".ardour", ".als"
    };

    public static bool Supports(string ext) =>
        !string.IsNullOrWhiteSpace(ext) && Exts.Contains(ext.StartsWith('.') ? ext : "." + ext);

    public static IEnumerable<string> Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("La ruta no puede estar vacía.", nameof(path));
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (!Supports(ext)) throw new NotSupportedException("Extensión no admitida: " + ext);
        if (!File.Exists(path)) throw new FileNotFoundException("No se encontró el archivo: " + path, path);

        byte[] data = Load(path);
        bool uri = ext is ".asx" or ".wax" or ".wvx" or ".smil" or ".smi";
        IEnumerable<string?> raws = ext switch
        {
            ".cue" => Directives(data, "file", false),
            ".ffconcat" => Directives(data, "file", true),
            _ => Xml(data, ext)
        };

        var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var result = new List<string>();
        foreach (string? raw in raws)
        {
            string? p = Norm(raw, uri);
            if (p is not null && seen.Add(p)) result.Add(p);
        }
        return result;
    }

    private static string? Norm(string? raw, bool uri)
    {
        if (raw is null) return null;
        string s = raw.Trim();
        if (s.Length == 0 || s.Contains('\0')) return null;

        bool file = s.StartsWith("file:", StringComparison.OrdinalIgnoreCase);
        int c = s.IndexOf(':');
        if (!file && c > 1 && IsScheme(s.AsSpan(0, c))) return null; // red, data:, etc.

        if (uri)
        {
            int h = s.IndexOfAny(['?', '#']);
            if (h >= 0) s = s[..h];
            try { if (!file) s = Uri.UnescapeDataString(s); } catch (UriFormatException) { return null; }
            if (s.Length == 0 || s.Equals("file:", StringComparison.OrdinalIgnoreCase)) return null;
        }
        if (file) return s;
        if (s.StartsWith(@"\\", StringComparison.Ordinal) || s.StartsWith("//", StringComparison.Ordinal)) return null;
        return s;
    }

    private static bool IsScheme(ReadOnlySpan<char> s)
    {
        if (s.Length == 0 || !char.IsAsciiLetter(s[0])) return false;
        foreach (char ch in s)
            if (!(char.IsAsciiLetterOrDigit(ch) || ch is '+' or '-' or '.')) return false;
        return true;
    }

    private static byte[] Load(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (fs.Length > Max) throw new InvalidDataException("El archivo supera el límite de 16 MiB: " + path);
        byte[] raw = Bounded(fs);
        if (raw.Length > 2 && raw[0] == 0x1f && raw[1] == 0x8b)
        {
            using var gz = new GZipStream(new MemoryStream(raw), CompressionMode.Decompress);
            raw = Bounded(gz);
        }
        return raw;
    }

    private static byte[] Bounded(Stream s)
    {
        using var ms = new MemoryStream();
        var buf = new byte[81920];
        int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0)
        {
            if (ms.Length + n > Max) throw new InvalidDataException("El contenido supera el límite de 16 MiB.");
            ms.Write(buf, 0, n);
        }
        return ms.ToArray();
    }

    // .cue (FILE "x" WAVE) y .ffconcat (file 'x'): lectura línea a línea, sin regex.
    private static List<string?> Directives(byte[] data, string key, bool singleQuote)
    {
        var res = new List<string?>();
        using var sr = new StreamReader(new MemoryStream(data), Encoding.UTF8, true);
        string? line;
        while ((line = sr.ReadLine()) is not null)
        {
            string t = line.Trim();
            if (t.Length <= key.Length + 1 || !t.StartsWith(key, StringComparison.OrdinalIgnoreCase)
                || !char.IsWhiteSpace(t[key.Length])) continue;
            string rest = t[key.Length..].TrimStart();
            if (rest.Length == 0) continue;
            char q = rest[0];
            if (q == '"' || (singleQuote && q == '\''))
            {
                int end = rest.IndexOf(q, 1);
                if (end > 1) res.Add(rest[1..end]);
            }
            else
            {
                int end = 0;
                while (end < rest.Length && !char.IsWhiteSpace(rest[end])) end++;
                res.Add(rest[..end]);
            }
        }
        return res;
    }

    private static string? Attr(XmlReader r, string name)
    {
        if (!r.HasAttributes) return null;
        for (bool ok = r.MoveToFirstAttribute(); ok; ok = r.MoveToNextAttribute())
        {
            if (string.Equals(r.LocalName, name, StringComparison.OrdinalIgnoreCase))
            {
                string v = r.Value;
                r.MoveToElement();
                return v;
            }
        }
        r.MoveToElement();
        return null;
    }

    private static List<string?> Xml(byte[] data, string ext)
    {
        var res = new List<string?>();
        string proj = "";
        var cfg = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = Max,
            IgnoreComments = true
        };
        try
        {
            using var r = XmlReader.Create(new MemoryStream(data), cfg);
            while (r.Read())
            {
                if (r.NodeType != XmlNodeType.Element) continue;
                string n = r.LocalName.ToLowerInvariant();
                switch (ext)
                {
                    case ".asx" or ".wax" or ".wvx":
                        if (n is "ref" or "entryref") res.Add(Attr(r, "href"));
                        break;
                    case ".smil" or ".smi":
                        if (n is "video" or "audio" or "img" or "ref") res.Add(Attr(r, "src"));
                        break;
                    case ".b4s":
                        if (n == "entry") res.Add(Attr(r, "playstring"));
                        break;
                    case ".ardour":
                    {
                        string? o = Attr(r, "origin");
                        if (n == "source" && o is not null && Path.IsPathRooted(o)
                            && string.Equals(Attr(r, "type"), "audio", StringComparison.OrdinalIgnoreCase)) res.Add(o);
                        break;
                    }
                    case ".aup":
                    {
                        if (n == "project") proj = Attr(r, "projname") ?? "";
                        else if (n.EndsWith("aliasblockfile", StringComparison.Ordinal))
                        {
                            string? a = Attr(r, "aliasfile");
                            if (a is not null && Path.IsPathRooted(a)) res.Add(a);
                        }
                        else if (n == "simpleblockfile")
                        {
                            // Solo si filename trae subcarpetas; si no, la ruta es ambigua y se omite.
                            string? f = Attr(r, "filename");
                            if (proj.Length > 0 && f is not null && f.IndexOfAny(Sep) >= 0
                                && !Path.IsPathRooted(f) && !Path.IsPathRooted(proj)
                                && !f.Contains("..") && !proj.Contains(".."))
                                res.Add(Path.Combine(proj, f));
                        }
                        break;
                    }
                    case ".als":
                        if (n == "fileref")
                        {
                            string? rel = null, abs = null;
                            using (var s = r.ReadSubtree())
                                while (s.Read())
                                {
                                    if (s.NodeType != XmlNodeType.Element) continue;
                                    if (s.LocalName == "RelativePath") rel = Attr(s, "Value");
                                    else if (s.LocalName == "Path") abs = Attr(s, "Value");
                                }
                            res.Add(string.IsNullOrWhiteSpace(rel) ? abs : rel); // prefiere la ruta relativa
                        }
                        break;
                }
            }
        }
        catch (XmlException e)
        {
            throw new InvalidDataException("XML no válido, malformado o con DTD prohibida: " + e.Message, e);
        }
        return res;
    }
}
