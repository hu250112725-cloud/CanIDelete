using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Tokens;

namespace CanIDelete;

// Walk the page dictionaries only. Do not render pages, extract attachments or execute actions.
internal static class PdfLinks
{
    public static IEnumerable<string> Read(string path, CancellationToken cancellation)
    {
        using var file = File.OpenRead(path);
        if (file.Length > 48 * 1024 * 1024) throw new InvalidDataException("PDF superior a 48 MiB.");
        using var pdf = PdfDocument.Open(file, new ParsingOptions { UseLenientParsing = false });
        var structure = pdf.Structure;
        var visited = new HashSet<DictionaryToken>(ReferenceEqualityComparer.Instance);
        int budget = 75000;
        IToken? Deref(IToken? token)
        {
            cancellation.ThrowIfCancellationRequested();
            if (--budget < 0) throw new InvalidDataException("El árbol de enlaces del PDF supera el límite.");
            if (token is IndirectReferenceToken reference) return structure.GetObject(reference.Data)?.Data;
            return token;
        }
        IToken? Get(DictionaryToken? dict, string field) =>
            dict != null && dict.TryGet(NameToken.Create(field), out IToken token) ? Deref(token) : null;
        string? Text(IToken? token) => token switch
        {
            StringToken v => v.Data, HexToken h => h.Data, NameToken n => n.Data, _ => null
        };
        var queue = new Stack<DictionaryToken>();
        if (Get(structure.Catalog.CatalogDictionary, "Pages") is not DictionaryToken root)
            throw new InvalidDataException("El PDF no contiene páginas reconocibles.");
        queue.Push(root);
        while (queue.TryPop(out var node))
        {
            if (!visited.Add(node)) continue;
            if (Get(node, "Kids") is ArrayToken pages)
                foreach (var child in pages.Data)
                    if (Deref(child) is DictionaryToken page) queue.Push(page);
            if (Get(node, "Annots") is not ArrayToken annotations) continue;
            foreach (var item in annotations.Data)
            {
                if (Deref(item) is not DictionaryToken annot || Text(Get(annot, "Subtype")) != "Link"
                    || Get(annot, "A") is not DictionaryToken action) continue;
                string? link = null;
                switch (Text(Get(action, "S")))
                {
                    case "URI":
                        link = Text(Get(action, "URI"));
                        if (link == null || !link.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) continue;
                        break;
                    case "GoToR":
                    case "Launch":
                        var spec = Get(action, "F");
                        link = spec is DictionaryToken obj ? Text(Get(obj, "UF")) ?? Text(Get(obj, "F")) : Text(spec);
                        break;
                }
                if (!string.IsNullOrWhiteSpace(link) && !link.Contains('\0')) yield return link;
            }
        }
    }
}
