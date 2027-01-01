using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;

namespace CanIDelete;

// Immutable preview. Copy only after an explicit click, and only if the input still matches.
public sealed class RepairPlan
{
    private readonly byte[] original, updated;
    private readonly string source, replacement, missing;
    public string Before { get; }
    public string After { get; }
    public int Count { get; }
    public string CopyPath { get; }
    private RepairPlan(string source, string missing, string replacement, byte[] original, byte[] updated,
        string before, string after, int count, string copyPath)
    {
        this.source = source;
        this.missing = missing;
        this.replacement = replacement;
        this.original = original;
        this.updated = updated;
        Before = before;
        After = after;
        Count = count;
        CopyPath = copyPath;
    }
    public static bool Supports(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".htm" or ".html" or ".xhtml" or ".vue" or ".svelte" or ".astro" or
        ".md" or ".markdown" or ".mdown" or ".mdx" or ".qmd" or ".rmd" or
        ".css" or ".scss" or ".sass" or ".less";

    static void CheckPaths(string source, string missing, string replacement)
    {
        if (Scanner.Probe(source) != true || Scanner.Probe(replacement) != true || !File.Exists(replacement) ||
            replacement.Equals(source, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Elige otro archivo local disponible, distinto del documento de origen.");
        if (Scanner.Probe(missing) != false) throw new IOException("El destino original ya no figura como ausente. Vuelve a analizar.");
    }

    static byte[] ReadBounded(FileStream file)
    {
        if (file.Length > 8388608) throw new IOException("El documento supera los 8 MiB.");
        var buffer = new byte[file.Length];
        file.ReadExactly(buffer);
        return buffer;
    }
    public static RepairPlan Preview(string source, string missing, string replacement)
    {
        if (!Supports(source)) throw new NotSupportedException("Usa la ruta nueva en el editor del proyecto.");
        CheckPaths(source, missing, replacement);
        using var file = File.OpenRead(source);
        byte[] original = ReadBounded(file);
        var utf8 = new UTF8Encoding(false, true);
        int prefix = original.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
        string text;
        try { text = utf8.GetString(original, prefix, original.Length - prefix); }
        catch (DecoderFallbackException) { throw new IOException("Solo se crean copias de documentos en UTF-8."); }
        if (text.Contains('\0')) throw new IOException("Documento binario o codificación no compatible.");
        string folder = Path.GetDirectoryName(source)!;
        string relative = Path.GetRelativePath(folder, replacement);
        string encoded = Path.IsPathRooted(relative) ? new Uri(replacement).AbsoluteUri :
            string.Join("/", relative.Split('\\').Select(Uri.EscapeDataString));
        string originalExt = Path.GetExtension(source).ToLowerInvariant();
        string ext = Readers.TextMode(originalExt);
        if (ext is ".htm" or ".html" && text.Contains("<base", StringComparison.OrdinalIgnoreCase))
            throw new IOException("El HTML define una ruta base. Actualiza el enlace manualmente.");
        var parts = new List<(int Start, int Length, string Before, string After)>();
        foreach (var link in Readers.TextLinks(ext, text))
        {
            if (!Readers.StaticLink(originalExt,link.Decoded)) continue;
            if (!string.Equals(Scanner.Resolve(source, link.Decoded), missing, StringComparison.OrdinalIgnoreCase)) continue;
            string prior = text.Substring(link.Start, link.Length);
            int at = prior.IndexOfAny(['?', '#']);
            string after = encoded + (at < 0 ? "" : prior[at..]);
            if (!Readers.StaticLink(originalExt,after) || !string.Equals(Scanner.Resolve(source, after), replacement, StringComparison.OrdinalIgnoreCase))
                throw new IOException("No se pudo validar la ruta corregida.");
            parts.Add((link.Start, link.Length, prior, after));
            if (parts.Count > 1024 || (long)parts.Count * encoded.Length > 8388608)
                throw new IOException("Demasiadas sustituciones para una copia automática.");
        }
        if (parts.Count == 0) throw new IOException("El enlace ya no aparece. Vuelve a analizar.");
        var sb = new StringBuilder(text.Length);
        int start = 0;
        foreach (var part in parts.OrderBy(p => p.Start))
        {
            if (part.Start < start) throw new IOException("Enlaces superpuestos. Revisa este documento manualmente.");
            sb.Append(text, start, part.Start - start).Append(part.After);
            start = part.Start + part.Length;
        }
        sb.Append(text, start, text.Length - start);
        var updated = utf8.GetBytes(sb.ToString());
        if (prefix > 0) updated = [.. Encoding.UTF8.Preamble, .. updated];
        if (updated.Length > 8388608) throw new IOException("La copia superaría el límite de 8 MiB.");
        for (int i = 1; i <= 100; i++)
        {
            string path = Path.Combine(folder, Path.GetFileNameWithoutExtension(source) + " - revisado" + (i == 1 ? "" : $" ({i})") + Path.GetExtension(source));
            if (!Path.Exists(path))
                return new(source, missing, replacement, original, updated, parts[0].Before, parts[0].After, parts.Count, path);
        }
        throw new IOException("No hay un nombre de copia disponible.");
    }
    public void SaveCopy()
    {
        CheckPaths(source, missing, replacement);
        using var input = File.OpenRead(source);
        if (!original.AsSpan().SequenceEqual(ReadBounded(input))) throw new IOException("El documento ha cambiado. Repite el análisis.");
        using var output = new FileStream(CopyPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        output.Write(updated);
    }
}
