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
    private static readonly Regex HtmlAttr = new(@"\b(?:href|src)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'>]+))", O, Tm);
    private static readonly Regex CssUrl = new(@"url\(\s*(?:""([^""]*)""|'([^']*)'|([^)\s]*))\s*\)", O, Tm);

    public static bool Supports(string extension) => extension is ".md" or ".svg" or ".htm" or ".html" or ".css" or ".docx" or ".xlsx" or ".pptx";

    public static IEnumerable<string> Read(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".docx" or ".xlsx" or ".pptx") return ReadOffice(path);
        if (!Supports(ext)) return Array.Empty<string>();
        return ReadText(path, ext);
    }

    private static IEnumerable<string> ReadText(string path, string ext)
    {
        string text = LoadText(path);
        var found = new List<string>();
        if (ext == ".svg")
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
        else if (ext == ".md")
        {
            foreach (Match m in MdInline.Matches(text)) found.Add(Clean(m.Groups[1].Value));
            foreach (Match m in MdDef.Matches(text)) found.Add(Clean(m.Groups[1].Value));
        }
        else
        {
            var rx = ext == ".css" ? CssUrl : HtmlAttr;
            foreach (Match m in rx.Matches(text))
                for (int i = 1; i <= 3; i++)
                    if (m.Groups[i].Success) { found.Add(ext == ".css" ? m.Groups[i].Value.Trim() : WebUtility.HtmlDecode(m.Groups[i].Value.Trim())); break; }
        }

        foreach (var s in found) if (s.Length > 0) yield return s;
    }

    private static string Clean(string s)
    {
        s = s.Trim();
        if (s.Length > 1 && s[0] == '<' && s[^1] == '>') s = s[1..^1];
        return WebUtility.HtmlDecode(s.Trim());
    }

    private static string LoadText(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (fs.Length > Max) throw new InvalidDataException("Texto superior a 8 MiB.");
        using var sr = new StreamReader(fs, Encoding.UTF8, true);
        return sr.ReadToEnd();
    }

    private static IEnumerable<string> ReadOffice(string path)
    {
        var found = new List<string>();
        if (new FileInfo(path).Length > 512L * 1024 * 1024) throw new InvalidDataException("Documento superior a 512 MiB.");
        using var zip = ZipFile.OpenRead(path);
        long total = 0;
        bool hasRelationships = false;
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = Max, CloseInput = true };
        foreach (var e in zip.Entries)
        {
            if (!e.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)) continue;
            hasRelationships = true;
            total += e.Length;
            if (e.Length > Max || total > Max) throw new InvalidDataException("Relaciones superiores a 8 MiB.");
            using var xr = XmlReader.Create(e.Open(), settings);
            while (xr.Read())
            {
                if (xr.NodeType != XmlNodeType.Element || xr.LocalName != "Relationship") continue;
                if (!string.Equals(xr.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)) continue;
                string? t = xr.GetAttribute("Target");
                if (!string.IsNullOrWhiteSpace(t)) found.Add(t.Trim());
            }
        }

        if (!hasRelationships) throw new InvalidDataException("Documento sin relaciones Open XML reconocibles.");
        return found;
    }
}
