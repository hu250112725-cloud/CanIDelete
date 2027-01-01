using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace CanIDelete;

// Supported literals are deliberately narrow: no interpreter, variable expansion or inferred search paths.
internal static class SourceReaders
{
    const int Limit = 8 * 1024 * 1024;
    static Regex Pattern(string re) => new(re, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(300));
    static readonly Regex Include = Pattern(@"^\s*#\s*include\s*""(?<p>[^""]+)""");
    static readonly Regex Py = Pattern(@"(?:^|[ (=,])(?:open|Path|Image\.open|read_csv|pd\.read_csv|pd\.read_excel|np\.load|cv2\.imread)\(\s*r?[""'](?<p>[^""']+)[""']\s*[,)]");
    static readonly Regex Lua = Pattern(@"(?:^|[ (=,])(?:dofile|loadfile|io\.open|love\.graphics\.newImage|love\.audio\.newSource)\s*\(\s*[""'](?<p>[^""']+)[""']\s*[,)]");
    static readonly Regex Ruby = Pattern(@"(?:^|[ (=,])(?:require_relative|File\.open|File\.read|load)\s*\(?\s*[""'](?<p>[^""']+)[""']\s*(?:[),]|$)");
    static readonly Regex R = Pattern(@"(?:^|[ (<-])(?:read\.csv|read\.table|readRDS|source|load|read_csv|read_excel)\s*\(\s*[""'](?<p>[^""']+)[""']\s*[,)]");
    static readonly Regex Shell = Pattern(@"^\s*(?:source|\.)\s+[""']?(?<p>[^""'\s;]+)[""']?\s*(?:$|;)");
    static readonly Regex Godot = Pattern(@"""(?<p>res://[^""]+)""");
    static readonly Regex Sfz = Pattern(@"(?:^|\s)sample\s*=\s*(?<p>[^=\r\n]+?)(?:\s+[A-Za-z0-9_]+=|$)");
    static readonly Regex Rtf = Pattern(@"(?i)\\fldinst\s+(?:HYPERLINK|INCLUDEPICTURE|INCLUDETEXT)\s+""(?<p>[^""]+)""");
    static readonly Regex CMake = Pattern(@"(?i)^\s*(?:include|add_subdirectory|configure_file)\s*\(\s*[""']?(?<p>[^""' )]+)");
    static Regex? Syntax(string ext) => ext switch
    {
        ".c" or ".cc" or ".cpp" or ".cxx" or ".h" or ".hpp" or ".hxx" or ".inl" or ".ino" or ".cu" or ".cuh"
        or ".glsl" or ".hlsl" or ".hlsli" or ".vert" or ".frag" or ".shader" => Include,
        ".py" or ".pyw" => Py,
        ".lua" => Lua, ".rb" => Ruby, ".r" => R,
        ".bash" or ".sh" or ".zsh" => Shell,
        ".godot" or ".gdshader" or ".gdshaderinc" or ".import" => Godot,
        ".sfz" => Sfz, ".rtf" => Rtf, ".cmake" => CMake,
        _ => null
    };
    public static bool Supports(string ext) => Syntax(ext) != null || ext is ".desktop" or ".webloc" or ".mmp";
    public static IEnumerable<string> Read(string path, string? mode = null)
    {
        string ext = mode ?? Path.GetExtension(path).ToLowerInvariant();
        using var file = File.OpenRead(path);
        if (file.Length > Limit) throw new InvalidDataException("Texto superior a 8 MiB.");
        if (ext is ".webloc" or ".mmp")
        {
            using var xml = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, MaxCharactersInDocument = Limit });
            bool url = false;
            while (xml.Read())
            {
                if (xml.NodeType != XmlNodeType.Element) continue;
                if (ext == ".mmp" && xml.LocalName is "audiofileprocessor" or "sampleclip" && xml.GetAttribute("src") is string sample)
                    yield return sample;
                if (ext != ".webloc") continue;
                if (xml.LocalName == "key") url = xml.ReadString() == "URL";
                else if (url && xml.LocalName == "string")
                {
                    string address = xml.ReadString();
                    if (address.StartsWith("file:",StringComparison.OrdinalIgnoreCase)) yield return address;
                    url = false;
                }
            }
            yield break;
        }
        var rule = Syntax(ext);
        using var reader = new StreamReader(file, new UTF8Encoding(false,true), true);
        bool comment = false;
        while (reader.ReadLine() is string line)
        {
            if (line.Length > 512 * 1024) throw new InvalidDataException("Línea de código demasiado larga.");
            line = line.Trim();
            if (ext == ".desktop")
            {
                if (line.StartsWith("URL=file:", StringComparison.OrdinalIgnoreCase)) yield return line[4..];
                continue;
            }
            if (rule == null) continue;
            if (rule == Include)
            {
                if (comment) { comment = !line.Contains("*/"); continue; }
                if (line.StartsWith("/*")) { comment = !line.Contains("*/"); continue; }
            }
            if (line.StartsWith("//") || line.StartsWith("--") || line.StartsWith(';') ||
                line.StartsWith('#') && rule != Include && rule != Godot) continue;
            foreach (Match hit in rule.Matches(line))
            {
                string value = hit.Groups["p"].Value.Trim();
                if (value.Length is 0 or > 32767 || value.IndexOfAny(['*','$','{','}','|','<','>','\0']) >= 0 || !Path.HasExtension(value)) continue;
                if (rule == Rtf) value = value.Replace(@"\\", @"\");
                if (rule == Godot && value.StartsWith("res://.godot/",StringComparison.OrdinalIgnoreCase)) continue;
                yield return value;
            }
        }
    }
}
