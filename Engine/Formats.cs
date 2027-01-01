namespace CanIDelete;

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

public static class Readers
{
    private const long Max = 8L * 1024 * 1024;
    private static readonly TimeSpan Tm = TimeSpan.FromSeconds(2);
    private const RegexOptions O = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex MdInline = new(@"!?\[[^\]]*\]\(\s*(<[^>]*>|[^)\s]+)(?:\s+(?:""[^""]*""|'[^']*'))?\s*\)", O, Tm);
    private static readonly Regex MdDef = new(@"^[ ]{0,3}\[[^\]]+\]:\s*(<[^>]*>|\S+)", O | RegexOptions.Multiline, Tm);
    private static readonly Regex CssUrl = new(@"url\(\s*(?:""([^""]*)""|'([^']*)'|([^)\s]*))\s*\)", O, Tm);

    private static readonly Regex CssImport = new(@"@import\s+(?:""([^""]*)""|'([^']*)')", O, Tm);
    static bool Office(string ext) => ext is ".docx" or ".docm" or ".dotx" or ".dotm"
        or ".xlsx" or ".xlsm" or ".xltx" or ".xltm" or ".xlsb" or ".pptx" or ".pptm"
        or ".potx" or ".potm" or ".ppsx" or ".ppsm" or ".vsdx" or ".vsdm";
    static bool OpenDocument(string ext) => ext is ".odt" or ".ods" or ".odp" or ".odg" or ".ott" or ".ots" or ".otp" or ".otg";
    internal static bool IsTemplate(string ext) => ext is ".xhtml" or ".vue" or ".svelte" or ".php" or ".astro" or ".aspx" or ".jsp"
        or ".cshtml" or ".razor" or ".mdx" or ".mdown" or ".qmd" or ".rmd" or ".scss" or ".sass" or ".less";
    public static bool Supports(string extension) => Office(extension) || OpenDocument(extension) || IsTemplate(extension)
        || extension is ".md" or ".markdown" or ".svg" or ".htm" or ".html" or ".css" or ".url";

    public static IEnumerable<string> Read(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (Office(ext) || OpenDocument(ext)) return ReadOffice(path, OpenDocument(ext));
        if (IsTemplate(ext)) return Template(path, ext);
        if (ext == ".markdown") ext = ".md";
        if (!Supports(ext)) return Array.Empty<string>();
        return ReadText(path, ext);
    }

    internal static string TextMode(string ext) => ext switch
    {
        ".markdown" or ".mdx" or ".mdown" or ".qmd" or ".rmd" => ".md",
        ".scss" or ".sass" or ".less" => ".css",
        _ when IsTemplate(ext) => ".html",
        _ => ext
    };

    internal static bool StaticLink(string ext, string link) => !IsTemplate(ext) ||
        (link.IndexOfAny(['{', '}', '$', '<', '>', '@']) < 0 && !link.StartsWith('~') &&
         (TextMode(ext) != ".css" || Path.HasExtension(link)));

    static IEnumerable<string> Template(string path, string ext)
    {
        foreach (var link in ReadText(path, TextMode(ext)))
            if (StaticLink(ext,link)) yield return link;
    }

    private static IEnumerable<string> ReadText(string path, string ext)
    {
        string text = LoadText(path);
        var found = new List<string>();
        if (ext == ".url")
        {
            foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries))
                if (line.StartsWith("URL=file:", StringComparison.OrdinalIgnoreCase)) found.Add(line[4..]);
        }
        else if (ext == ".svg")
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = Max };
            using var xml = XmlReader.Create(new StringReader(text), settings);
            while (xml.Read())
            {
                if (xml.NodeType != XmlNodeType.Element || !xml.MoveToFirstAttribute()) continue;
                do
                {
                    if (xml.LocalName == "href") found.Add(xml.Value);
                    else if (xml.Value.Contains("url(", StringComparison.OrdinalIgnoreCase))
                        foreach (Match m in CssUrl.Matches(xml.Value))
                            for (int i = 1; i <= 3; i++) if (m.Groups[i].Success) { found.Add(m.Groups[i].Value); break; }
                } while (xml.MoveToNextAttribute());
                xml.MoveToElement();
            }
        }
        else foreach (var span in TextLinks(ext, text)) found.Add(span.Decoded);

        foreach (var s in found) if (s.Length > 0) yield return s;
    }

    // The reader and repair preview share the same spans. Never replace unrelated prose or attributes.
    internal readonly record struct TextLink(int Start, int Length, string Decoded);
    internal static IEnumerable<TextLink> TextLinks(string ext, string text)
    {
        if (ext is ".html" or ".htm")
        {
            foreach (var span in HtmlLinks(text)) yield return span;
            yield break;
        }
        if (ext == ".css")
        {
            // Mask comments without changing offsets used by the copy preview.
            var chars = text.ToCharArray();
            for (int i = 0; i + 1 < chars.Length; i++)
            {
                if (chars[i] is '"' or '\'')
                {
                    char q = chars[i];
                    while (++i < chars.Length && chars[i] != q) if (chars[i] == '\\') i++;
                }
                else if (chars[i] == '/' && chars[i+1] == '*')
                {
                    int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    int stop = end < 0 ? chars.Length : end + 2;
                    Array.Fill(chars, ' ', i, stop - i);
                    i = stop - 1;
                }
            }
            text = new string(chars);
        }
        Regex[] patterns = ext switch { ".md" => [MdInline, MdDef], ".css" => [CssUrl, CssImport], _ => [] };
        foreach (var rx in patterns)
            foreach (Match m in rx.Matches(text))
                for (int i = 1; i < m.Groups.Count; i++)
                {
                    var g = m.Groups[i];
                    if (!g.Success) continue;
                    var value = g.Value;
                    bool wrap = ext == ".md" && value.StartsWith('<') && value.EndsWith('>');
                    int pad = wrap ? 1 : 0;
                    if (wrap) value = value[1..^1];
                    string decoded = ext == ".css" ? value : WebUtility.HtmlDecode(value);
                    yield return new(g.Index + pad, g.Length - 2 * pad, decoded.Trim());
                    break;
                }
    }

    // Preserve URL positions in srcset. A data URI can contain a comma in the URL itself.
    static IEnumerable<TextLink> Sources(string text,int start,int end)
    {
        int i = start;
        while (i < end)
        {
            while (i < end && (char.IsWhiteSpace(text[i]) || text[i] == ',')) i++;
            int first = i;
            while (i < end && !char.IsWhiteSpace(text[i])) i++;
            int last = i;
            while (last > first && text[last-1] == ',') last--;
            if (last > first && !text.AsSpan(first,last-first).StartsWith("data:",StringComparison.OrdinalIgnoreCase))
                yield return new(first,last-first,WebUtility.HtmlDecode(text[first..last]));
            if (last == i) while (i < end && text[i] != ',') i++;
        }
    }

    // JavaScript assignments, comments and arbitrary text aren't HTML links.
    // Positions are retained so repair previews can modify the original URL without serializing the page.
    static IEnumerable<TextLink> HtmlLinks(string html)
    {
        int i = 0;
        while ((i = html.IndexOf('<', i)) >= 0)
        {
            if (html.AsSpan(i).StartsWith("<!--"))
            {
                int end = html.IndexOf("-->", i + 4, StringComparison.Ordinal);
                if (end < 0) yield break;
                i = end + 3;
                continue;
            }
            if (++i >= html.Length) yield break;
            if (!char.IsAsciiLetter(html[i])) continue;
            int start = i;
            while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] is not ('>' or '/')) i++;
            string tag = html[start..i].ToLowerInvariant();
            while (i < html.Length)
            {
                if (html[i] == '>') { i++; break; }
                if (char.IsWhiteSpace(html[i]) || html[i] is '/' or '=') { i++; continue; }
                start = i;
                while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] is not ('>' or '/' or '=')) i++;
                string name = html[start..i];
                while (i < html.Length && char.IsWhiteSpace(html[i])) i++;
                if (i >= html.Length || html[i] != '=') continue;
                i++;
                while (i < html.Length && char.IsWhiteSpace(html[i])) i++;
                if (i >= html.Length) yield break;
                char quote = html[i] is '"' or '\'' ? html[i++] : '\0';
                start = i;
                if (quote == '\0')
                {
                    while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] != '>') i++;
                }
                else
                {
                    i = html.IndexOf(quote, start);
                    if (i < 0) yield break;
                }
                if (name.Equals("src", StringComparison.OrdinalIgnoreCase) || name.Equals("href", StringComparison.OrdinalIgnoreCase)
                    || (tag == "video" && name.Equals("poster", StringComparison.OrdinalIgnoreCase))
                    || (tag == "object" && name.Equals("data", StringComparison.OrdinalIgnoreCase)))
                    yield return new(start, i - start, WebUtility.HtmlDecode(html[start..i]).Trim());
                else if ((tag is "img" or "source" && name.Equals("srcset",StringComparison.OrdinalIgnoreCase))
                    || (tag == "link" && name.Equals("imagesrcset",StringComparison.OrdinalIgnoreCase)))
                    foreach (var link in Sources(html,start,i)) yield return link;
                else if (name.Equals("style",StringComparison.OrdinalIgnoreCase))
                    foreach (var link in TextLinks(".css",html[start..i]))
                        yield return new(start + link.Start,link.Length,WebUtility.HtmlDecode(link.Decoded));
                if (quote != '\0') i++;
            }
            if (tag is "script" or "style" or "textarea" or "title" or "xmp" or "iframe")
            {
                string close = "</" + tag;
                int content = i;
                do
                {
                    int end = html.IndexOf(close, i, StringComparison.OrdinalIgnoreCase);
                    if (end < 0) yield break;
                    i = end + close.Length;
                } while (i < html.Length && html[i] != '>' && !char.IsWhiteSpace(html[i]));
                if (tag == "style")
                    foreach (var link in TextLinks(".css",html[content..(i-close.Length)]))
                        yield return new(content + link.Start,link.Length,link.Decoded);
                int gt = html.IndexOf('>', i);
                if (gt < 0) yield break;
                i = gt + 1;
            }
        }
    }

    internal static string LoadText(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (fs.Length > Max) throw new InvalidDataException("Texto superior a 8 MiB.");
        using var sr = new StreamReader(fs, Encoding.UTF8, true);
        return sr.ReadToEnd();
    }

    internal static IEnumerable<string> ReadOffice(string path, bool odf)
    {
        var found = new List<string>();
        if (new FileInfo(path).Length > 512L * 1024 * 1024) throw new InvalidDataException("Documento superior a 512 MiB.");
        using var zip = ZipFile.OpenRead(path);
        long total = 0;
        bool hasRelationships = false;
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = Max, CloseInput = true };
        foreach (var e in zip.Entries)
        {
            if (odf ? e.FullName is not ("content.xml" or "styles.xml") : !e.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)) continue;
            if (!odf || e.FullName == "content.xml") hasRelationships = true;
            total += e.Length;
            if (e.Length > Max || total > Max) throw new InvalidDataException("Relaciones superiores a 8 MiB.");
            using var xr = XmlReader.Create(e.Open(), settings);
            while (xr.Read())
            {
                if (xr.NodeType != XmlNodeType.Element) continue;
                if (odf)
                {
                    string? link = xr.GetAttribute("href", "http://www.w3.org/1999/xlink")?.Trim();
                    // Embedded objects live in the ZIP. Only consider paths explicitly pointing outside.
                    if (link != null && (link.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
                        || link.StartsWith("../", StringComparison.Ordinal) || Path.IsPathFullyQualified(link)))
                        found.Add(link);
                    continue;
                }
                if (xr.LocalName != "Relationship") continue;
                if (!string.Equals(xr.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)) continue;
                string? t = xr.GetAttribute("Target");
                if (!string.IsNullOrWhiteSpace(t)) found.Add(t.Trim());
            }
        }

        if (!hasRelationships) throw new InvalidDataException(odf ? "Documento sin content.xml." : "Documento sin relaciones Open XML reconocibles.");
        return found;
    }
}
