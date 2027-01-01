using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;

namespace CanIDelete;

// Recognize explicitly typed file fields. Plain text and delimited tables must contain a path, not just a name.
internal static class StructuredReaders
{
    const int Limit = 8 * 1024 * 1024;
    static readonly HashSet<string> XmlFiles = new(StringComparer.OrdinalIgnoreCase) {
        ".xml", ".xaml", ".axaml", ".resx", ".config", ".xsl", ".xslt", ".xsd", ".slnx", ".csproj", ".vbproj",
        ".fsproj", ".vcxproj", ".wixproj", ".proj", ".props", ".targets", ".nuspec", ".manifest", ".ui", ".qrc"
    };
    static readonly HashSet<string> Keys = new(StringComparer.OrdinalIgnoreCase) {
        "file", "filename", "filepath", "path", "src", "href", "source", "icon", "image", "logo", "texture", "background",
        "stylesheet", "template", "include", "input", "main", "entry", "sound", "audio", "video", "poster", "font",
        "files", "images", "scripts", "styles", "assets", "icons", "sources", "paths", "extends", "schema", "script", "url"
    };
    public static bool Supports(string ext) => XmlFiles.Contains(ext) || ext is
        ".txt" or ".ini" or ".cfg" or ".conf" or ".toml" or ".properties" or ".yaml" or ".yml" or ".json" or ".jsonc"
        or ".ipynb" or ".sln" or ".csv" or ".tsv" or ".tex" or ".ltx" or ".rst" or ".adoc" or ".asciidoc";
    static readonly Regex Explicit = new(
        @"\\(?:includegraphics|input|include|includepdf|lstinputlisting|bibliography|addbibresource)\*?\s*(?:\[[^\]\r\n]*\]\s*)?\{([^{}\r\n]+)\}",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(500));

    public static IEnumerable<string> Read(string path, string? mode = null)
    {
        string ext = mode ?? Path.GetExtension(path).ToLowerInvariant();
        using var file = File.OpenRead(path);
        if (file.Length > Limit) throw new InvalidDataException("Documento de texto superior a 8 MiB.");
        if (XmlFiles.Contains(ext) || ExtendedCatalog.Family(ext) == "xml")
        {
            foreach (string link in ReadXml(file, ext)) yield return link;
            yield break;
        }
        using var reader = new StreamReader(file, new UTF8Encoding(false, true), true);
        if (ext is ".json" or ".jsonc" or ".ipynb")
        {
            using var doc = JsonDocument.Parse(reader.ReadToEnd(), new JsonDocumentOptions {
                CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 48
            });
            if (ext == ".ipynb")
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("cells", out var cells)
                    || cells.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Cuaderno sin celdas.");
                foreach (var cell in cells.EnumerateArray())
                {
                    if (cell.ValueKind != JsonValueKind.Object || !cell.TryGetProperty("cell_type", out var t) ||
                        t.ToString() != "markdown" || !cell.TryGetProperty("source", out var src)) continue;
                    string text = src.ValueKind == JsonValueKind.Array ? string.Concat(src.EnumerateArray()) : src.ToString();
                    foreach (var link in Readers.TextLinks(".md", text)) yield return link.Decoded;
                }
            }
            else foreach (var link in JsonPaths(doc.RootElement, false)) yield return link;
            yield break;
        }
        while (reader.ReadLine() is string row)
        {
            string line = row.Trim();
            if (line.Length == 0 || line[0] is '#' or ';' or '%' || line.StartsWith("//")) continue;
            if (ext is ".csv" or ".tsv" or ".txt")
            {
                char delimiter = ext == ".tsv" ? '\t' : ',';
                IEnumerable<string> values = ext == ".txt" ? [line] : Cells(line, delimiter);
                foreach (var cell in values)
                    if (Local(cell, true) is string link) yield return link;
            }
            else if (ext == ".sln")
            {
                if (!line.StartsWith("Project(", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = line.Split('"');
                if (parts.Length >= 8 && Local(parts[5]) is string link) yield return link;
            }
            else if (ext is ".tex" or ".ltx")
            {
                int comment = line.IndexOf('%');
                foreach (Match m in Explicit.Matches(comment < 0 ? line : line[..comment]))
                    if (Local(m.Groups[1].Value) is string link) yield return link;
            }
            else if (ext == ".rst")
            {
                if (line.StartsWith(".. image::") || line.StartsWith(".. figure::") || line.StartsWith(".. include::"))
                    if (Local(line[(line.IndexOf("::", StringComparison.Ordinal) + 2)..]) is string link) yield return link;
            }
            else if (ext is ".adoc" or ".asciidoc")
            {
                if (!(line.StartsWith("image:") || line.StartsWith("include::") || line.StartsWith("video::") || line.StartsWith("audio::"))) continue;
                int start = line.IndexOf(':'), end = line.IndexOf('[');
                if (end > start && Local(line[(start + 1)..end].TrimStart(':')) is string link) yield return link;
            }
            else
            {
                int split = ext is ".yaml" or ".yml" ? line.IndexOf(':') : line.IndexOf('=');
                if (split <= 0) continue;
                string key = line[..split].Trim().TrimStart('-', ' ').Trim('\'', '"');
                if (!Keys.Contains(key)) continue;
                string val = line[(split + 1)..].Trim();
                int comment = val.IndexOf(" #", StringComparison.Ordinal);
                if (comment > 0) val = val[..comment];
                if (Local(val) is string link) yield return link;
            }
        }
    }
    static IEnumerable<string> Cells(string line, char delimiter)
    {
        int start = 0;
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            if (!quoted && line[i] == delimiter)
            {
                yield return line[start..i];
                start = i + 1;
            }
        }
        if (!quoted) yield return line[start..];
    }
    internal static string? Local(string raw, bool requireSeparator = false)
    {
        string s = raw.Trim().Trim('"', '\'');
        if (s.Length == 0 || s.Length > 32767 || s[0] is '#' or '/' || s.StartsWith(@"\\") ||
            s.IndexOfAny(['*', '|', '<', '>', '{', '}', '$', '"', '\r', '\n', '\0']) >= 0 ||
            s.Contains("://") && !s.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return null;
        if (requireSeparator && !s.Contains('\\') && !s.Contains('/')) return null;
        string ext = Path.GetExtension(s.Split('?', '#')[0]);
        if (ext.Length < 2 || ext.Length > 20 || !char.IsAsciiLetter(ext[1]) && !char.IsAsciiDigit(ext[1])) return null;
        foreach (char ch in ext.AsSpan(1)) if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_')) return null;
        return s;
    }
    static IEnumerable<string> JsonPaths(JsonElement value, bool field)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in value.EnumerateObject())
                foreach (var link in JsonPaths(prop.Value, Keys.Contains(prop.Name))) yield return link;
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in value.EnumerateArray())
                foreach (var link in JsonPaths(child, field)) yield return link;
        }
        else if (field && value.ValueKind == JsonValueKind.String && Local(value.GetString()!) is string path)
            yield return path;
    }
    internal static IEnumerable<string> ReadXml(Stream file, string ext)
    {
        using var xml = XmlReader.Create(file, new XmlReaderSettings {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = Limit });
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element) continue;
            string tag = xml.LocalName;
            if ((ext == ".qrc" && tag == "file") || (ext == ".ui" && tag is "pixmap" or "normaloff") ||
                tag is "HintPath" or "ApplicationIcon" or "AssemblyOriginatorKeyFile" or "ApplicationManifest" or "FilePath"
                || (ext == ".appxmanifest" && tag == "Logo") || (ext == ".eww" && tag == "path")
                || (ext == ".ewp" && tag == "name") || (ext == ".project" && tag == "location"))
            {
                if (!xml.IsEmptyElement && Local(xml.ReadString()) is string textLink) yield return textLink;
                continue;
            }
            if (ext == ".resx" && tag == "data" && xml.GetAttribute("type")?.Contains("ResXFileRef") == true)
            {
                using var tree = xml.ReadSubtree();
                while (tree.Read()) if (tree.NodeType == XmlNodeType.Element && tree.LocalName == "value" &&
                    Local(tree.ReadString().Split(';')[0]) is string dataLink) yield return dataLink;
                continue;
            }
            if (!xml.MoveToFirstAttribute()) continue;
            do
            {
                string name = xml.LocalName;
                if (name is "href" or "src" or "Source" or "ImageSource" or "Icon" or "file" or "schemaLocation"
                    or "configSource" or "Include" or "Project" or "location" || (ext == ".slnx" && name == "Path")
                    || name is "RelativePath" or "FileName" or "fileref" or "codebase"
                    || (name == "filename" && tag is "Unit" or "Project" or "Depends")
                    || (tag == "Filename" && name == "Value")
                    || (tag is "File" or "Project" or "Asset" && name == "Path")
                    || (ext == ".cproject" && tag == "entry" && name == "name" && xml.Value.Contains('/'))
                    || (ext == ".tei" && tag == "graphic" && name == "url")
                    || (ext == ".appinstaller" && name == "Uri")
                    || (ext == ".manifest" && tag == "file" && name == "name"))
                {
                    if (tag is "PackageReference" or "Reference" or "PackageVersion" or "FrameworkReference") continue;
                    if (Local(xml.Value) is string link) yield return link;
                }
            } while (xml.MoveToNextAttribute());
            xml.MoveToElement();
        }
    }
}
