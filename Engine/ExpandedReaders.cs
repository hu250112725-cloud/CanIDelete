using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Xml;

namespace CanIDelete;

internal static class ExpandedReaders
{
    const int Max = 8 * 1024 * 1024;
    static readonly Regex Quoted = new(@"""([^""]+)""", RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(300));

    static string Text(string path, string ext)
    {
        using var file = File.OpenRead(path);
        if (file.Length > Max) throw new InvalidDataException("Archivo de texto superior a 8 MiB.");
        using Stream input = ext switch
        {
            ".sifz" => new GZipStream(file,CompressionMode.Decompress),
            ".mmpz" => new ZLibStream(file,CompressionMode.Decompress),
            _ => file
        };
        using var reader = new StreamReader(input,new UTF8Encoding(false,true),true);
        var result = new StringBuilder();
        var chunk = new char[8192];
        int count;
        while ((count = reader.Read(chunk)) > 0)
        {
            if (count + result.Length > Max) throw new InvalidDataException("Demasiado texto descomprimido.");
            if (chunk.AsSpan(0,count).Contains('\0')) throw new InvalidDataException("El archivo es binario. Se requiere una variante de texto.");
            result.Append(chunk,0,count);
        }
        return result.ToString();
    }

    public static IEnumerable<string> Read(string path,string ext,string family,CancellationToken token)
    {
        if (family == "named")
        {
            string alias = ExtendedCatalog.Names[ext];
            if (alias == "docker") { family = "docker"; ext = "docker"; }
            else if (alias == ".cmake" || alias == ".rb") return SourceReaders.Read(path,alias);
            else { ext = alias; family = ExtendedCatalog.Family(ext)!; }
        }
        switch (family)
        {
            case "office": return Readers.ReadOffice(path,false);
            case "odf": return Readers.ReadOffice(path,true);
            case "ole": return LegacyOffice.Read(path,ext,token);
            case "js": return WebAssets.Read(path);
            case "include": return SourceReaders.Read(path,".h");
            case "script": return SourceReaders.Read(path,ext switch
            {
                ".pyi" or ".pyx" or ".pxi" or ".sage" or ".ipy" => ".py",
                ".rake" or ".gemspec" or ".ru" or ".podspec" or ".rbw" or ".builder" => ".rb",
                ".luau" or ".rockspec" => ".lua", ".rprofile" => ".r", _ => ".sh"
            });
            case "xml": return StructuredReaders.Read(path,ext);
            case "tex": return StructuredReaders.Read(path,".tex");
            case "doc": return StructuredReaders.Read(path,ext == ".rest" ? ".rst" : ".adoc");
        }
        if (ext == ".fbx" && FbxBinary.TryRead(path,token) is { } textures) return textures;
        string text = Text(path,ext);
        if (family == "unity") return UnityIndex.Parse(text,ext == ".meta");
        if (ext == ".fbx" && !text.Contains("FBX",StringComparison.OrdinalIgnoreCase) && !text.Contains("Objects:",StringComparison.Ordinal) ||
            ext == ".usd" && !text.TrimStart().StartsWith("#usda",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Cabecera de FBX o USD de texto no reconocida.");
        if (family is "html" or "md" or "css")
            return Readers.TextLinks("." + family,text).Select(x => x.Decoded).Where(x =>
                x.Length is > 0 and <= 32767 && x.IndexOfAny(['{','}','$','<','>','@']) < 0 &&
                !x.StartsWith('~') && (family != "css" || Path.HasExtension(x)));
        var raw = family switch
        {
            "model" => ModelReaders.Parse(ext,text),
            _ when ext is ".scon" or ".yyp" or ".yy" or ".code-workspace" or ".sublime-project" or ".sublime-workspace" or ".slnf" => Json(text,ext),
            _ when ext is ".fodt" or ".fods" or ".fodp" or ".fodg" or ".dae" or ".x3d" or ".urdf" or ".sdf" or ".mjcf" or ".xacro" or ".world" or ".tx" or ".tps" or ".plist" or ".scml" or ".gmx" or ".pex" or ".sif" or ".sifz" or ".melt" or ".xges" or ".mpd" or ".ism" or ".ismc" or ".ttml" or ".dfxp" or ".zpl" or ".wmx" or ".smil2" or ".sml" or ".mmpz" or ".h2song" or ".h2playlist" or ".ardour.bak" or ".xcworkspacedata" => Xml(text,ext),
            _ => LiteralRules.Read(ext,text,token)
        };
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string s in raw)
        {
            token.ThrowIfCancellationRequested();
            if (s.Length > 32767 || s.Contains('\0') || s.Contains("://") && !s.StartsWith("file:",StringComparison.OrdinalIgnoreCase)) continue;
            var link = StructuredReaders.Local(s);
            if (link != null && !link.Contains("$(") && !link.StartsWith('~'))
                result.Add(link);
            if (result.Count > 20000) throw new InvalidDataException("Demasiados destinos locales en un archivo.");
        }
        return result;
    }

    static IEnumerable<string> Json(string text,string ext)
    {
        using var doc = JsonDocument.Parse(text,new JsonDocumentOptions { MaxDepth=48, AllowTrailingCommas=true, CommentHandling=JsonCommentHandling.Skip });
        IEnumerable<string> Visit(JsonElement node,string key,string parent)
        {
            if (node.ValueKind == JsonValueKind.Array)
                foreach (var child in node.EnumerateArray())
                    foreach (var value in Visit(child,key,parent)) yield return value;
            if (node.ValueKind == JsonValueKind.Object)
                foreach (var prop in node.EnumerateObject())
                    foreach (var value in Visit(prop.Value,prop.Name,key)) yield return value;
            if (node.ValueKind != JsonValueKind.String) yield break;
            bool isFile = ext switch
            {
                ".yy" or ".yyp" => key == "path" && parent is "id" or "parent" or "resource" or "spriteId" or "objectId",
                ".scon" => key == "name" && parent == "file",
                ".slnf" => key == "path" && parent == "solution",
                ".code-workspace" => key is "program" or "outFile" or "runtimeExecutable",
                _ => key == "file"
            };
            if (isFile) yield return node.GetString()!;
        }
        foreach (var p in Visit(doc.RootElement,"","")) yield return p;
    }

    internal static IEnumerable<string> Xml(string text,string ext)
    {
        using var xml = XmlReader.Create(new StringReader(text),new XmlReaderSettings {
            XmlResolver=null, DtdProcessing=DtdProcessing.Ignore, MaxCharactersInDocument=Max, MaxCharactersFromEntities=512 });
        var names = new string[65];
        var attributes = new string?[65];
        string plistKey = "";
        while (xml.Read())
        {
            if (xml.Depth >= names.Length) throw new InvalidDataException("Demasiados niveles XML.");
            if (xml.NodeType != XmlNodeType.Element) continue;
            int depth = xml.Depth;
            string tag = names[depth] = xml.LocalName;
            string parent = depth > 0 ? names[depth-1] : "";
            attributes[depth] = xml.GetAttribute("name");
            string? a(string field) => xml.GetAttribute(field);
            string? s = ext switch
            {
                ".fodt" or ".fods" or ".fodp" or ".fodg" => xml.GetAttribute("href","http://www.w3.org/1999/xlink"),
                ".x3d" when tag is "ImageTexture" or "MovieTexture" or "Inline" or "AudioClip" => a("url"),
                ".urdf" or ".xacro" when tag is "mesh" or "texture" or "include" => a("filename"),
                ".mjcf" when tag is "texture" or "mesh" or "include" or "hfield" => a("file"),
                ".tx" or ".tsx" when tag is "image" or "tileset" => a("source"),
                ".tx" or ".tsx" when tag == "object" => a("template"),
                ".tx" or ".tsx" when tag == "property" && a("type") == "file" => a("value"),
                ".scml" when tag == "file" => a("name"),
                ".pex" when tag == "texture" => a("name"),
                ".melt" when tag is "producer" or "chain" => a("resource"),
                ".xges" when tag == "asset" && a("extractable-type-name") == "GESUriClip" => a("id"),
                ".mpd" when tag == "SegmentURL" => a("media"),
                ".mpd" when tag == "Initialization" => a("sourceURL"),
                ".ismc" when tag == "StreamIndex" => a("Url"),
                ".ism" or ".ismc" or ".ttml" or ".dfxp" or ".smil2" or ".sml" or ".zpl" when tag.ToLowerInvariant() is "video" or "audio" or "img" or "image" or "ref" or "media" => a("src"),
                ".wmx" when tag.Equals("ref",StringComparison.OrdinalIgnoreCase) => a("href") ?? a("HREF"),
                ".mmpz" when tag is "audiofileprocessor" or "sampleclip" => a("src"),
                ".ardour.bak" when tag == "Source" => a("name"),
                ".xcworkspacedata" when tag == "FileRef" => a("location")?.Replace("group:","").Replace("absolute:",""),
                _ => null
            };
            if (s != null)
            {
                if (ext == ".x3d" && s.Contains('"'))
                {
                    foreach (Match m in Quoted.Matches(s)) yield return m.Groups[1].Value;
                }
                else yield return s;
            }
            if (xml.IsEmptyElement) continue;
            if (ext is ".plist" or ".tps" && tag == "key") { plistKey = xml.ReadString(); continue; }
            bool body = ext switch
            {
                ".dae" => tag == "init_from" && parent == "image" || tag == "ref" && parent == "init_from",
                ".sdf" or ".world" => tag == "uri" && parent is "mesh" or "include" or "script" || tag is "albedo_map" or "normal_map" or "metalness_map" or "roughness_map",
                ".plist" => tag == "string" && plistKey is "textureFileName" or "realTextureFileName" or "textureFilename",
                ".tps" => tag is "filename" or "fileName",
                ".gmx" => tag is "sprite" or "object" or "room" or "sound" or "frame" or "background" or "script",
                ".melt" => tag == "property" && a("name") == "resource",
                ".sif" or ".sifz" => tag == "string" && depth > 0 && attributes[depth-1] == "filename",
                ".mpd" => tag == "BaseURL",
                ".h2song" or ".h2playlist" => tag is "filename" or "song" or "script",
                _ => false
            };
            if (body) { string value=xml.ReadString().Trim(); if (value.Length > 0) yield return value; plistKey = ""; }
        }
    }
}
