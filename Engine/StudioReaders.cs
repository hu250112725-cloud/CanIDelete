using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml;

namespace CanIDelete;

internal static class StudioReaders
{
    private const long MaxBytes = 16L * 1024 * 1024;
    private const int MaxRefs = 100_000, MaxPath = 32_767;

    private static readonly HashSet<string> Exts = new(StringComparer.Ordinal)
    {
        ".aepx", ".fcpxml", ".xmeml", ".otio", ".edl", ".ma", ".usda", ".atlas", ".fnt"
    };

    private static string Norm(string? e)
    {
        e = (e ?? "").Trim().ToLowerInvariant();
        return e.Length > 0 && e[0] != '.' ? "." + e : e;
    }

    public static bool Supports(string ext) => Exts.Contains(Norm(ext));

    public static IEnumerable<string> Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("La ruta no puede estar vacía.", nameof(path));
        var ext = Norm(Path.GetExtension(path));
        if (!Exts.Contains(ext)) throw new NotSupportedException($"Extensión no admitida: '{ext}'.");
        var fi = new FileInfo(path);
        if (!fi.Exists) throw new FileNotFoundException($"No se encontró el archivo: {path}", path);
        if (fi.Length > MaxBytes) throw new InvalidDataException("El archivo supera el límite de 16 MiB.");

        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? v)
        {
            v = v?.Trim();
            if (v is not null && Local(v) && seen.Add(v))
            {
                if (found.Count >= MaxRefs) throw new InvalidDataException("Demasiadas referencias en el proyecto.");
                found.Add(v);
            }
        }

        try
        {
            switch (ext)
            {
                case ".aepx": Xml(path, new() { ["fileReference"] = "fullpath" }, Add); break;
                case ".fcpxml": Xml(path, new() { ["asset"] = "src", ["media-rep"] = "src" }, Add); break;
                case ".xmeml": Xml(path, new() { ["pathurl"] = "" }, Add); break;
                case ".otio": Otio(path, Add); break;
                case ".edl": Edl(path, Add); break;
                case ".ma": Maya(path, Add); break;
                case ".usda": Usd(path, Add); break;
                case ".atlas": Atlas(path, Add); break;
                case ".fnt": Fnt(path, Add); break;
            }
        }
        catch (Exception e) when (e is XmlException or JsonException)
        {
            throw new InvalidDataException($"El archivo '{Path.GetFileName(path)}' está dañado o no tiene un formato válido.", e);
        }
        return found;
    }

    // ---- XML (empty attribute name = element text) ----
    private static void Xml(string path, Dictionary<string, string> map, Action<string?> add)
    {
        // Final Cut XML can declare a DOCTYPE. Ignore it entirely and never resolve external entities.
        XmlScan(path, DtdProcessing.Ignore, map, add);
    }

    private static void XmlScan(string path, DtdProcessing dtd, Dictionary<string, string> map, Action<string?> add)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = dtd, XmlResolver = null, MaxCharactersInDocument = MaxBytes,
            MaxCharactersFromEntities = 1024, CloseInput = true,
            IgnoreComments = true, IgnoreProcessingInstructions = true, IgnoreWhitespace = true
        };
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var r = XmlReader.Create(fs, settings);
        while (!r.EOF)
        {
            if (r.NodeType == XmlNodeType.Element && map.TryGetValue(r.LocalName, out var attr))
            {
                if (attr.Length == 0) { add(r.ReadElementContentAsString()); continue; }
                add(r.GetAttribute(attr));
            }
            r.Read();
        }
    }

    // ---- OpenTimelineIO: ExternalReference.target_url only ----
    private static void Otio(string path, Action<string?> add)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var doc = JsonDocument.Parse(fs, new JsonDocumentOptions
        {
            MaxDepth = 128, CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true
        });
        Walk(doc.RootElement, 0, add);
    }

    private static void Walk(JsonElement e, int depth, Action<string?> add)
    {
        if (depth > 120) return;
        if (e.ValueKind == JsonValueKind.Object)
        {
            if (e.TryGetProperty("OTIO_SCHEMA", out var s) && s.ValueKind == JsonValueKind.String
                && s.GetString()!.StartsWith("ExternalReference", StringComparison.Ordinal)
                && e.TryGetProperty("target_url", out var u) && u.ValueKind == JsonValueKind.String)
                add(u.GetString());
            foreach (var p in e.EnumerateObject()) Walk(p.Value, depth + 1, add);
        }
        else if (e.ValueKind == JsonValueKind.Array)
            foreach (var i in e.EnumerateArray()) Walk(i, depth + 1, add);
    }

    // ---- EDL: "* SOURCE FILE: path" comments only ----
    private static void Edl(string path, Action<string?> add)
    {
        foreach (var line in File.ReadLines(path))
        {
            var t = line.TrimStart();
            if (t.Length == 0 || t[0] != '*') continue;
            t = t[1..].TrimStart();
            if (t.StartsWith("SOURCE FILE:", StringComparison.OrdinalIgnoreCase)) add(t[12..]);
        }
    }

    // ---- Maya ASCII: "file -r ... "path";" and 'setAttr ".ftn" -type "string" "path";' ----
    private static void Maya(string path, Action<string?> add)
    {
        foreach (var line in File.ReadLines(path))
        {
            var t = line.TrimStart();
            if (!t.StartsWith("file ", StringComparison.Ordinal) && !t.StartsWith("setAttr ", StringComparison.Ordinal)) continue;
            var tk = Tokens(t);
            if (tk.Count < 3 || tk[0].Quoted || !tk[^1].Quoted) continue;
            if (tk[0].Text == "file")
            {
                if (tk.Any(x => !x.Quoted && x.Text is "-r" or "-rdi" or "-reference")) add(tk[^1].Text);
            }
            else if (tk[1].Quoted && tk[1].Text is ".ftn" or ".fileTextureName") add(tk[^1].Text);
        }
    }

    private static List<(string Text, bool Quoted)> Tokens(string s)
    {
        var res = new List<(string, bool)>();
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < s.Length && res.Count < 64; i++)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c) || c == ';') continue;
            sb.Clear();
            if (c == '"')
            {
                for (i++; i < s.Length && s[i] != '"'; i++)
                {
                    if (s[i] == '\\' && i + 1 < s.Length)
                    {
                        i++;
                        if (s[i] != '\\' && s[i] != '"') sb.Append('\\');
                    }
                    sb.Append(s[i]);
                }
                res.Add((sb.ToString(), true));
            }
            else
            {
                for (; i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != ';'; i++) sb.Append(s[i]);
                res.Add((sb.ToString(), false));
            }
        }
        return res;
    }

    // ---- USD ASCII: @path@ and @@@path@@@ asset references (outside strings/comments) ----
    private static void Usd(string path, Action<string?> add)
    {
        foreach (var line in File.ReadLines(path))
        {
            char q = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (q != '\0') { if (c == '\\') i++; else if (c == q) q = '\0'; continue; }
                if (c == '#') break;
                if (c == '"' || c == '\'') { q = c; continue; }
                if (c != '@') continue;
                bool tri = string.CompareOrdinal(line, i, "@@@", 0, 3) == 0;
                string d = tri ? "@@@" : "@";
                int s = i + d.Length, e = line.IndexOf(d, s, StringComparison.Ordinal);
                if (e < 0) break;
                add(line[s..e]);
                i = e + d.Length - 1;
            }
        }
    }

    // ---- Spine .atlas: unindented page line (no ':') followed by unindented "size:" ----
    private static void Atlas(string path, Action<string?> add)
    {
        var l = File.ReadAllLines(path);
        for (int i = 0; i < l.Length; i++)
        {
            if (l[i].Length == 0 || char.IsWhiteSpace(l[i][0]) || l[i].Contains(':')) continue;
            int j = i + 1;
            while (j < l.Length && l[j].Trim().Length == 0) j++;
            if (j < l.Length && l[j].StartsWith("size:", StringComparison.Ordinal)) add(l[i]);
        }
    }

    // ---- BMFont .fnt: XML <page file=".."/> or text 'page id=0 file=".."' (binary skipped) ----
    private static void Fnt(string path, Action<string?> add)
    {
        var first = File.ReadLines(path).FirstOrDefault(x => x.Trim().Length > 0)?.TrimStart('\uFEFF', ' ', '\t');
        if (first is null || first.StartsWith("BMF", StringComparison.Ordinal)) return;
        if (first[0] == '<') { Xml(path, new() { ["page"] = "file" }, add); return; }
        foreach (var line in File.ReadLines(path))
        {
            var t = line.TrimStart('\uFEFF', ' ', '\t');
            if (!t.StartsWith("page ", StringComparison.Ordinal)) continue;
            int k = t.IndexOf("file=", StringComparison.Ordinal);
            if (k < 0) continue;
            k += 5;
            if (k < t.Length && t[k] == '"')
            {
                int e = t.IndexOf('"', k + 1);
                if (e > 0) add(t[(k + 1)..e]);
            }
            else add(new string(t.Skip(k).TakeWhile(ch => !char.IsWhiteSpace(ch)).ToArray()));
        }
    }

    // ---- Filter: local, explicit, non-placeholder references; returned raw ----
    private static bool Local(string s)
    {
        if (s.Length == 0 || s.Length > MaxPath || s.Any(char.IsControl)) return false;
        if ((s.Contains('<') && s.Contains('>')) || s.Contains("${") || s.Contains("$(") || s.Contains("{{")
            || s.Contains('`') || s.Contains("##") || s.Contains('*') || s.Contains('?')) return false;
        for (int i = s.IndexOf('%'); i >= 0; i = s.IndexOf('%', i + 1))
        {
            int j = i + 1;
            if (j < s.Length && s[j] == '0') while (j < s.Length && char.IsDigit(s[j])) j++;
            if (j < s.Length && s[j] == 'd' && (j == i + 1 || j - i >= 3)) return false;
        }
        int c = s.IndexOf(':');
        if (c > 1 && char.IsLetter(s[0]) && s[..c].All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '+' or '-' or '.'))
        {
            if (!s.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return false; // http, data, urn...
            if (s.StartsWith("file://", StringComparison.OrdinalIgnoreCase) && s.Length > 7 && s[7] != '/')
            {
                int e = s.IndexOf('/', 7);
                var host = e < 0 ? s[7..] : s[7..e];
                return host.Equals("localhost", StringComparison.OrdinalIgnoreCase);
            }
        }
        return true;
    }
}
