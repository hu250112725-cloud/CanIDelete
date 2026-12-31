#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace CanIDelete;

internal static class MediaReaders
{
    private const long MaxBytes = 16L * 1024 * 1024;

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    { ".m3u", ".m3u8", ".pls", ".wpl", ".xspf", ".kdenlive", ".mlt", ".osp", ".rpp" };

    private static readonly HashSet<string> Generators = new(StringComparer.OrdinalIgnoreCase)
    { "color", "colour", "noise", "count", "tone", "pango", "qtext", "kdenlivetitle", "webvfx" };

    public static bool Supports(string ext)
    {
        if (string.IsNullOrWhiteSpace(ext)) return false;
        ext = ext.Trim();
        return Extensions.Contains(ext[0] == '.' ? ext : "." + ext);
    }

    public static IEnumerable<string> Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("La ruta del archivo no puede estar vacía.", nameof(path));
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (!Extensions.Contains(ext))
            throw new NotSupportedException($"Formato no compatible: '{ext}'.");

        using var ms = Load(path);
        var found = new List<string>();
        try
        {
            switch (ext)
            {
                case ".m3u":
                case ".m3u8":
                    found.AddRange(Lines(ms).Where(l => !l.StartsWith('#')));
                    break;
                case ".pls":
                    found.AddRange(Lines(ms).Select(PlsValue).OfType<string>());
                    break;
                case ".wpl":
                    found.AddRange(Xml(ms).Descendants().Where(e => Is(e, "media"))
                        .Select(e => (string?)e.Attribute("src")).OfType<string>());
                    break;
                case ".xspf":
                    found.AddRange(Xml(ms).Descendants()
                        .Where(e => Is(e, "location") && e.Parent is { } p && Is(p, "track"))
                        .Select(e => Unescape(Clean(e.Value))).OfType<string>());
                    break;
                case ".kdenlive":
                case ".mlt":
                    found.AddRange(Mlt(Xml(ms)));
                    break;
                case ".osp":
                    found.AddRange(Osp(ms));
                    break;
                case ".rpp":
                    found.AddRange(Lines(ms).Select(RppFile).OfType<string>());
                    break;
            }
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException(
                $"El XML de '{Path.GetFileName(path)}' no es válido, está dañado o contiene una DTD no permitida (línea {ex.LineNumber}).", ex);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"El JSON de '{Path.GetFileName(path)}' no es válido o excede los límites permitidos.", ex);
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return found.Select(Clean).OfType<string>().Where(seen.Add).ToList();
    }

    private static MemoryStream Load(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
            if (fs.CanSeek && fs.Length > MaxBytes)
                throw new InvalidDataException("El archivo supera el límite de 16 MiB.");
            var ms = new MemoryStream();
            var buf = new byte[81920];
            int n;
            while ((n = fs.Read(buf, 0, buf.Length)) > 0)
            {
                if (ms.Length + n > MaxBytes)
                {
                    ms.Dispose();
                    throw new InvalidDataException("El archivo supera el límite de 16 MiB.");
                }
                ms.Write(buf, 0, n);
            }
            ms.Position = 0;
            return ms;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new IOException($"No se pudo leer '{Path.GetFileName(path)}': {ex.Message}", ex);
        }
    }

    private static string Decode(Stream s)
    {
        foreach (var enc in new Encoding[] { new UTF8Encoding(false, true), Encoding.Latin1 })
        {
            try
            {
                s.Position = 0;
                using var r = new StreamReader(s, enc, true, 4096, true);
                return r.ReadToEnd();
            }
            catch (DecoderFallbackException) { }
        }
        throw new InvalidDataException("No se pudo decodificar el texto del archivo.");
    }

    private static string[] Lines(Stream s) =>
        Decode(s).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static XDocument Xml(Stream s)
    {
        s.Position = 0;
        var cfg = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxBytes,
            IgnoreProcessingInstructions = true
        };
        using var r = XmlReader.Create(s, cfg);
        return XDocument.Load(r);
    }

    private static bool Is(XElement e, string name) =>
        e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

    private static string? PlsValue(string line)
    {
        int i = line.IndexOf('=');
        if (i < 5 || !line.StartsWith("File", StringComparison.OrdinalIgnoreCase)) return null;
        string key = line[4..i].Trim();
        return key.Length > 0 && key.All(char.IsAsciiDigit) ? line[(i + 1)..] : null;
    }

    private static string? RppFile(string line)
    {
        if (line.Length < 6 || !line.StartsWith("FILE", StringComparison.Ordinal) || !char.IsWhiteSpace(line[4])) return null;
        string rest = line[4..].TrimStart();
        if (rest.Length == 0) return null;
        char q = rest[0];
        if (q is '"' or '\'' or '`')
        {
            int end = rest.IndexOf(q, 1);
            return end > 0 ? rest[1..end] : null;
        }
        int sp = rest.IndexOfAny(new[] { ' ', '\t' });
        return sp < 0 ? rest : rest[..sp];
    }

    private static List<string> Osp(Stream s)
    {
        s.Position = 0;
        var list = new List<string>();
        using var doc = JsonDocument.Parse(s, new JsonDocumentOptions { MaxDepth = 32 });
        var root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("files", out var files)
            && files.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in files.EnumerateArray())
                if (f.ValueKind == JsonValueKind.Object && f.TryGetProperty("path", out var p)
                    && p.ValueKind == JsonValueKind.String && p.GetString() is { } value)
                    list.Add(value);
        }
        return list;
    }

    private static IEnumerable<string> Mlt(XDocument doc)
    {
        string? root = doc.Root is { } m && Is(m, "mlt") ? Clean((string?)m.Attribute("root")) : null;
        if (root is null || !Path.IsPathFullyQualified(root)) root = null;

        foreach (var owner in doc.Descendants())
        {
            var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in owner.Elements().Where(c => Is(c, "property")))
                if ((string?)p.Attribute("name") is { } n) props.TryAdd(n, p.Value.Trim());

            string? svc = props.GetValueOrDefault("mlt_service") ?? (string?)owner.Attribute("mlt_service");
            if (props.Count == 0 || (svc is not null && Generators.Contains(svc))) continue;

            props.TryGetValue("resource", out var res);
            if (res is not null && string.Equals(svc, "timewarp", StringComparison.OrdinalIgnoreCase))
            {
                int i = res.IndexOf(':');
                if (props.ContainsKey("warp_resource")) res = null; // evita doble conteo
                else if (i > 0 && double.TryParse(res[..i], NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                    res = res[(i + 1)..];
            }

            var candidates = new[] { res, props.GetValueOrDefault("warp_resource"),
                props.GetValueOrDefault("kdenlive:proxy"), props.GetValueOrDefault("kdenlive:originalurl") };
            foreach (var v in candidates)
            {
                if (string.IsNullOrEmpty(v) || v == "-" || v[0] is '#' or '%' || v.Contains(":#")) continue;
                if (Clean(v) is { } c) yield return Resolve(c, root);
            }
        }
    }

    private static string Resolve(string value, string? root) =>
        root is null || Path.IsPathRooted(value) || value.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            ? value : Path.Combine(root, value);

    private static string? Unescape(string? v) =>
        v is not null && v.Contains('%') && !v.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            ? Uri.UnescapeDataString(v) : v;

    private static string? Clean(string? s)
    {
        s = s?.Trim().Trim('\uFEFF');
        if (string.IsNullOrEmpty(s) || s.Any(char.IsControl) || IsRemote(s)) return null;
        return s;
    }

    private static bool IsRemote(string s)
    {
        if (s.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return true;
        if (s.StartsWith(@"\\?\", StringComparison.Ordinal)) return false;
        if (s.StartsWith(@"\\", StringComparison.Ordinal) || s.StartsWith("//", StringComparison.Ordinal)) return true;
        if (s.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            string r = s[5..];
            if (!r.StartsWith("//", StringComparison.Ordinal)) return false;
            r = r[2..];
            if (r.StartsWith("//", StringComparison.Ordinal)) return true;
            return !(r.Length == 0 || r[0] == '/' || (r.Length > 1 && r[1] == ':')
                || r.StartsWith("localhost/", StringComparison.OrdinalIgnoreCase));
        }
        int i = s.IndexOf(':');
        return i >= 0 && !(i == 1 && char.IsAsciiLetter(s[0]));
    }
}
