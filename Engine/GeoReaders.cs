using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Xml;

namespace CanIDelete;

internal static class GeoReaders
{
    private const int MaxBytes = 16 * 1024 * 1024;
    private const long MaxZipBytes = 256L * 1024 * 1024;
    private const string XLink = "http://www.w3.org/1999/xlink";

    // .ts y .tsx se omiten a propósito (ambiguos con TypeScript/Qt); .geojson no contiene referencias fiables.
    private static readonly HashSet<string> Exts = new(StringComparer.OrdinalIgnoreCase)
        { ".qgs", ".qgz", ".qlr", ".kml", ".gpx", ".vrt", ".tmx", ".tmj", ".tsj", ".gml" };

    public static bool Supports(string ext)
    {
        if (string.IsNullOrWhiteSpace(ext)) return false;
        ext = ext.Trim();
        return Exts.Contains(ext.StartsWith('.') ? ext : "." + ext);
    }

    public static IEnumerable<string> Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("La ruta del archivo no es válida.", nameof(path));
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (!Exts.Contains(ext)) return Array.Empty<string>();

        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? raw, bool qgis, bool absOnly)
        {
            string? v = Clean(raw, qgis);
            if (v is null || (absOnly && !Path.IsPathRooted(v))) return;
            if (seen.Add(v)) found.Add(v);
        }

        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (ext == ".qgz")
            {
                if (fs.Length > MaxZipBytes)
                    throw new IOException("El archivo comprimido supera el límite de 256 MiB.");
                using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
                var entry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".qgs", StringComparison.OrdinalIgnoreCase))
                    ?? throw new IOException("El archivo .qgz no contiene ningún proyecto .qgs.");
                if (entry.Length > MaxBytes)
                    throw new IOException("El proyecto .qgs interno supera el límite de 16 MiB descomprimido.");
                using var es = entry.Open();
                ParseXml(ReadBounded(es), ".qgs", Add);
            }
            else if (ext is ".tmj" or ".tsj")
            {
                if (fs.Length > MaxBytes) throw new IOException("El archivo supera el límite de 16 MiB.");
                ParseJson(ReadBounded(fs), Add);
            }
            else
            {
                if (fs.Length > MaxBytes) throw new IOException("El archivo supera el límite de 16 MiB.");
                ParseXml(ReadBounded(fs), ext, Add);
            }
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("El archivo está dañado o no tiene un formato válido.", ex);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException("El archivo XML no es válido o contiene una DTD prohibida.", ex);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("El archivo JSON no es válido o excede la profundidad permitida.", ex);
        }
        return found;
    }

    private static MemoryStream ReadBounded(Stream s)
    {
        var ms = new MemoryStream();
        var buf = new byte[81920];
        int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0)
        {
            if (ms.Length + n > MaxBytes)
                throw new IOException("El contenido supera el límite de 16 MiB.");
            ms.Write(buf, 0, n);
        }
        ms.Position = 0;
        return ms;
    }

    private static void ParseXml(Stream stream, string ext, Action<string?, bool, bool> add)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 0,
            MaxCharactersInDocument = MaxBytes,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true
        };
        using var r = XmlReader.Create(stream, settings);
        while (!r.EOF)
        {
            if (r.NodeType != XmlNodeType.Element) { r.Read(); continue; }
            string n = r.LocalName;
            switch (ext)
            {
                case ".qgs" or ".qlr" when n == "datasource":
                    add(r.ReadElementContentAsString(), true, false);
                    continue;
                case ".kml" when n == "href":
                    add(r.ReadElementContentAsString(), false, false);
                    continue;
                case ".vrt" when n == "SourceFilename":
                    bool rel = r.GetAttribute("relativeToVRT")?.Trim() == "1";
                    add(r.ReadElementContentAsString(), false, !rel);
                    continue;
                case ".gpx" when n == "link":
                    add(r.GetAttribute("href"), false, false);
                    break;
                case ".gml":
                    add(r.GetAttribute("href", XLink), false, false);
                    break;
                case ".tmx":
                    if (n is "tileset" or "image") add(r.GetAttribute("source"), false, false);
                    else if (n == "object") add(r.GetAttribute("template"), false, false);
                    break;
            }
            r.Read();
        }
    }

    private static void ParseJson(Stream stream, Action<string?, bool, bool> add)
    {
        using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            MaxDepth = 64,
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
        var stack = new Stack<JsonElement>();
        stack.Push(doc.RootElement);
        while (stack.Count > 0)
        {
            var e = stack.Pop();
            if (e.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in e.EnumerateArray()) stack.Push(item);
            }
            else if (e.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in e.EnumerateObject())
                {
                    if (p.Value.ValueKind == JsonValueKind.String)
                    {
                        if (p.Name is "image" or "source" or "template") add(p.Value.GetString(), false, false);
                    }
                    else stack.Push(p.Value);
                }
            }
        }
    }

    // Devuelve la referencia sin procesar (sin decodificar) o null si no es una ruta local simple.
    private static string? Clean(string? raw, bool qgis)
    {
        if (raw is null) return null;
        string s = raw.Trim();
        if (qgis)
        {
            int bar = s.IndexOf('|');
            if (bar >= 0) s = s[..bar].Trim();
            if (s.IndexOfAny(['=', '\'', '"', '<', '>', '*']) >= 0) return null; // SQL, credenciales, cadenas de BD
        }
        else
        {
            int frag = s.IndexOf('#');
            if (frag >= 0) s = s[..frag].Trim();
        }
        if (s.Length == 0 || s.IndexOfAny(['\0', '?']) >= 0) return null;
        if (s.StartsWith(@"\\") || s.StartsWith("//") || s.StartsWith("/vsi", StringComparison.OrdinalIgnoreCase)) return null;
        if (s.StartsWith("file:///", StringComparison.OrdinalIgnoreCase)) return s;
        int c = s.IndexOf(':');
        if (c >= 0 && (c != 1 || !char.IsAsciiLetter(s[0]) || s.IndexOf(':', 2) >= 0)) return null; // esquemas remotos/URI
        return s;
    }
}
