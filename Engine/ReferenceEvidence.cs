using System;
using System.IO;
using System.Text;
using System.Threading;

namespace CanIDelete;

public sealed record ReferenceEvidence(int Number, string Left, string Link, string Right)
{
    // Resolve the exact span again. Never display an arbitrary substring match or serialize the snippet.
    public static ReferenceEvidence? Find(Report report, string from, string to, CancellationToken token)
    {
        string ext = Path.GetExtension(from).ToLowerInvariant();
        if (ext is ".markdown" or ".mdown" or ".mdx" or ".rmd" or ".qmd") ext = ".md";
        if (ext is ".scss" or ".sass" or ".less") ext = ".css";
        if (Readers.IsTemplate(ext)) ext = ".html";
        if (ext is not (".html" or ".htm" or ".md" or ".css")) return null;
        token.ThrowIfCancellationRequested();
        if (Scanner.Probe(from) != true) return null;
        using var file = File.OpenRead(from);
        if (file.Length > 8 * 1024 * 1024) return null;
        using var reader = new StreamReader(file, new UTF8Encoding(false,true), true);
        string text = reader.ReadToEnd();
        foreach (var span in Readers.TextLinks(ext, text))
        {
            token.ThrowIfCancellationRequested();
            if (!to.Equals(Scanner.Resolve(from,span.Decoded), StringComparison.OrdinalIgnoreCase)) continue;
            var left = text.AsSpan(0, span.Start);
            int line = left.Count('\n') + 1;
            int start = Math.Max(left.LastIndexOf('\n') + 1, span.Start - 45);
            int end = span.Start + span.Length;
            int last = text.IndexOfAny(['\r','\n'],end);
            last = Math.Min(end + 45, last < 0 ? text.Length : last);
            return new(line, text[start..span.Start].TrimStart(),
                span.Length > 100 ? text.Substring(span.Start, 98) + "…" : text.Substring(span.Start,span.Length),
                text[end..last].TrimEnd());
        }
        return null;
    }
}
