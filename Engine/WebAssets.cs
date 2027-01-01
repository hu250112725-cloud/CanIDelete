using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace CanIDelete;

// Only explicit, relative resource paths. No package resolution, code execution or guessing extensions.
internal static class WebAssets
{
    public static bool Supports(string ext) => ext is ".js" or ".jsx" or ".ts" or ".tsx" or ".mjs" or ".cjs" or ".webmanifest";
    public static IEnumerable<string> Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > 8 * 1024 * 1024) throw new InvalidDataException("Archivo web superior a 8 MiB.");
        using var reader = new StreamReader(file, new UTF8Encoding(false, true), true);
        string text = reader.ReadToEnd();
        if (path.EndsWith(".tsx",StringComparison.OrdinalIgnoreCase) &&
            (text.TrimStart().StartsWith("<tileset",StringComparison.Ordinal) ||
             text.TrimStart().StartsWith("<?xml",StringComparison.Ordinal) && text.Contains("<tileset",StringComparison.Ordinal)))
            return ExpandedReaders.Xml(text,".tsx");
        return path.EndsWith(".webmanifest", StringComparison.OrdinalIgnoreCase) ? Manifest(text) : Imports(text);
    }

    static IEnumerable<string> Manifest(string text)
    {
        using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 32 });
        if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Manifiesto web inválido.");
        foreach (var list in new[] { "icons", "screenshots", "shortcuts" })
        {
            if (!doc.RootElement.TryGetProperty(list, out var items) || items.ValueKind != JsonValueKind.Array) continue;
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                if (item.TryGetProperty(list == "shortcuts" ? "url" : "src", out var src) && src.ValueKind == JsonValueKind.String)
                    yield return src.GetString()!;
                if (item.TryGetProperty("icons", out var icons) && icons.ValueKind == JsonValueKind.Array)
                    foreach (var icon in icons.EnumerateArray())
                        if (icon.ValueKind == JsonValueKind.Object && icon.TryGetProperty("src", out var link) && link.ValueKind == JsonValueKind.String)
                            yield return link.GetString()!;
            }
        }
    }

    static IEnumerable<string> Imports(string text)
    {
        string prev = "", prior = "";
        bool declaration = false;
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i++];
            if (char.IsWhiteSpace(c)) continue;
            if (c == '/' && i < text.Length && text[i] == '/')
            {
                while (i < text.Length && text[i] is not ('\r' or '\n')) i++;
                continue;
            }
            if (c == '/' && i < text.Length && text[i] == '*')
            {
                int end = text.IndexOf("*/", i + 1, StringComparison.Ordinal);
                if (end < 0) yield break;
                i = end + 2;
                continue;
            }
            string token;
            if (c is '"' or '\'' or (char)96)
            {
                int start = i;
                bool literal = c != 96;
                while (i < text.Length && text[i] != c)
                {
                    if (text[i] == '\\') { literal = false; i++; }
                    i++;
                }
                if (i >= text.Length) yield break;
                int end = i++;
                bool call = prev == "(" && prior is "require" or "import" or "URL";
                if (literal && (call || (declaration && prev is "from" or "import")))
                {
                    int k = i;
                    while (k < text.Length && char.IsWhiteSpace(text[k])) k++;
                    string path = text[start..end];
                    bool local = path.StartsWith("./", StringComparison.Ordinal) || path.StartsWith("../", StringComparison.Ordinal);
                    bool valid = !call || (k < text.Length && text[k] == ')');
                    if (call && prior == "URL")
                    {
                        valid = k < text.Length && text[k] == ',' && text.AsSpan(k + 1).TrimStart().StartsWith("import.meta.url)");
                        local = true;
                    }
                    if (local && valid && Path.HasExtension(path.Split('?', '#')[0])) yield return path;
                    declaration = false;
                }
                token = "string";
            }
            else if (char.IsLetterOrDigit(c) || c is '_' or '$')
            {
                int start = i - 1;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '_' or '$')) i++;
                token = text[start..i];
                if (token is "import" or "export") declaration = prev != ".";
            }
            else
            {
                token = c.ToString();
                if (c == ';' || (prev == "import" && c is '(' or '.')) declaration = false;
            }
            prior = prev;
            prev = token;
        }
    }
}
