#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace CanIDelete;

internal static class SceneReaders
{
    private const int MaxBytes = 16 * 1024 * 1024;
    private static readonly char[] Ws = { ' ', '\t' };

    public static bool Supports(string ext)
    {
        if (string.IsNullOrWhiteSpace(ext)) return false;
        return ext.Trim().TrimStart('.').ToLowerInvariant() is "gltf" or "glb" or "obj" or "mtl" or "tscn" or "tres" or "gd";
    }

    public static IEnumerable<string> Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("La ruta no puede estar vacía.", nameof(path));
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) || path.Contains("://", StringComparison.Ordinal))
            throw new NotSupportedException("Solo se admiten archivos locales.");
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (!Supports(ext)) throw new NotSupportedException("Extensión no admitida: " + ext);
        if (!File.Exists(path)) throw new FileNotFoundException("No se encontró el archivo: " + path);

        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? p) { if (p != null && IsLocal(p) && seen.Add(p)) found.Add(p); }

        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
            switch (ext)
            {
                case ".glb": Gltf(ReadGlbJson(fs), Add); break;
                case ".gltf": Gltf(ReadBounded(fs, fs.Length), Add); break;
                default:
                    foreach (string line in Lines(ReadBounded(fs, fs.Length)))
                    {
                        if (ext == ".gd") Gd(line, Add);
                        else if (ext == ".obj") Obj(line, Add);
                        else if (ext == ".mtl") Mtl(line, Add);
                        else if (line.StartsWith("[ext_resource", StringComparison.Ordinal)) Add(Attr(line, "path"));
                    }
                    break;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new IOException("No se pudo leer el archivo: " + e.Message, e);
        }
        return found;
    }

    private static byte[] ReadBounded(Stream s, long n)
    {
        if (n < 0 || n > MaxBytes) throw new InvalidDataException("El archivo o fragmento supera el límite de 16 MiB.");
        var b = new byte[n];
        s.ReadExactly(b);
        return b;
    }

    private static byte[] ReadGlbJson(FileStream fs)
    {
        if (fs.Length < 20) throw new InvalidDataException("El archivo GLB está incompleto.");
        Span<byte> h = stackalloc byte[20];
        fs.ReadExactly(h);
        if (BinaryPrimitives.ReadUInt32LittleEndian(h) != 0x46546C67)
            throw new InvalidDataException("La cabecera GLB no es válida.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(h[4..]) != 2)
            throw new InvalidDataException("Solo se admite glTF versión 2.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(h[8..]) != fs.Length)
            throw new InvalidDataException("El tamaño del GLB no coincide con su cabecera.");
        uint len = BinaryPrimitives.ReadUInt32LittleEndian(h[12..]);
        if (BinaryPrimitives.ReadUInt32LittleEndian(h[16..]) != 0x4E4F534A)
            throw new InvalidDataException("El primer bloque GLB no es JSON.");
        if (len > MaxBytes) throw new InvalidDataException("El bloque JSON supera el límite de 16 MiB.");
        if (20L + len > fs.Length) throw new InvalidDataException("El bloque JSON excede el tamaño del archivo.");
        return ReadBounded(fs, len);
    }

    private static IEnumerable<string> Lines(byte[] bytes)
    {
        using var r = new StringReader(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
        string? l;
        while ((l = r.ReadLine()) is not null) yield return l;
    }

    private static void Gltf(byte[] json, Action<string?> add)
    {
        var mem = json.AsMemory(json.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0);
        while (mem.Length > 0 && mem.Span[^1] == 0) mem = mem[..^1];
        try
        {
            using var doc = JsonDocument.Parse(mem, new JsonDocumentOptions { MaxDepth = 64, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("El JSON de glTF debe ser un objeto.");
            foreach (string key in new[] { "images", "buffers" })
            {
                if (!doc.RootElement.TryGetProperty(key, out var arr) || arr.ValueKind != JsonValueKind.Array) continue;
                foreach (var item in arr.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("uri", out var u) && u.ValueKind == JsonValueKind.String)
                        add(GltfUri(u.GetString()!));
                }
            }
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("JSON de glTF no válido: " + e.Message, e);
        }
    }

    private static string GltfUri(string uri)
    {
        uri = uri.Trim();
        int h = uri.IndexOfAny(['?', '#']);
        if (h >= 0) uri = uri[..h];
        if (uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return uri;
        return Uri.UnescapeDataString(uri);
    }

    private static void Obj(string line, Action<string?> add)
    {
        string t = line.Trim();
        if (t.Length > 6 && t.StartsWith("mtllib", StringComparison.Ordinal) && char.IsWhiteSpace(t[6]))
            add(t[6..].Trim());
    }

    private static void Mtl(string line, Action<string?> add)
    {
        string t = line.Trim();
        int sp = t.IndexOfAny(Ws);
        if (sp <= 0) return;
        string key = t[..sp];
        if (key.StartsWith("map_", StringComparison.OrdinalIgnoreCase) ||
            key.ToLowerInvariant() is "bump" or "disp" or "decal" or "refl" or "norm")
            add(MapPath(t[sp..].Trim()));
    }

    private static string MapPath(string rest)
    {
        int options = 0;
        while (rest.StartsWith('-'))
        {
            if (++options > 32) throw new InvalidDataException("Demasiadas opciones de textura.");
            int sp = rest.IndexOfAny(Ws);
            string opt = (sp < 0 ? rest : rest[..sp]).ToLowerInvariant();
            rest = sp < 0 ? "" : rest[sp..].TrimStart();
            bool vec = opt is "-o" or "-s" or "-t";
            int args = vec ? 3 : opt is "-mm" ? 2
                : opt is "-blendu" or "-blendv" or "-cc" or "-clamp" or "-imfchan" or "-bm" or "-texres" or "-type" ? 1 : 0;
            for (int i = 0; i < args && rest.Length > 0; i++)
            {
                int e = rest.IndexOfAny(Ws);
                string tok = e < 0 ? rest : rest[..e];
                if (vec && i > 0 && !double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) break;
                rest = e < 0 ? "" : rest[e..].TrimStart();
            }
        }
        return rest;
    }

    private static string? Attr(string t, string name)
    {
        string key = name + "=\"";
        for (int i = t.IndexOf(key, StringComparison.Ordinal); i >= 0; i = t.IndexOf(key, i + 1, StringComparison.Ordinal))
        {
            if (i > 0 && !char.IsWhiteSpace(t[i - 1])) continue;
            var sb = new StringBuilder();
            for (int j = i + key.Length; j < t.Length; j++)
            {
                if (t[j] == '\\' && j + 1 < t.Length) { sb.Append(t[++j]); continue; }
                if (t[j] == '"') return sb.ToString();
                sb.Append(t[j]);
            }
            return null;
        }
        return null;
    }

    private static void Gd(string line, Action<string?> add)
    {
        if (line.TrimStart().StartsWith('#')) return;
        int comment = line.IndexOf('#');
        if (comment >= 0) line = line[..comment];
        foreach (string fn in new[] { "preload(", "load(" })
        {
            for (int i = line.IndexOf(fn, StringComparison.Ordinal); i >= 0; i = line.IndexOf(fn, i + 1, StringComparison.Ordinal))
            {
                if (i > 0 && (char.IsLetterOrDigit(line[i - 1]) || line[i - 1] == '_')) continue;
                int j = i + fn.Length;
                while (j < line.Length && char.IsWhiteSpace(line[j])) j++;
                if (j >= line.Length || (line[j] != '"' && line[j] != '\'')) continue;
                int e = line.IndexOf(line[j], j + 1);
                if (e < 0) continue;
                int k = e + 1;
                while (k < line.Length && char.IsWhiteSpace(line[k])) k++;
                if (k < line.Length && line[k] == ')' && line.IndexOf('\\', j, e - j) < 0)
                    add(line.Substring(j + 1, e - j - 1));
            }
        }
    }

    private static bool IsLocal(string p)
    {
        if (p.Length == 0 || p.IndexOf('\0') >= 0) return false;
        if (p.StartsWith("//", StringComparison.Ordinal) || p.StartsWith(@"\\", StringComparison.Ordinal)) return false;
        int c = p.IndexOf(':');
        if (c < 2) return c != 0;
        foreach (char ch in p.AsSpan(0, c))
            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('+' or '.' or '-')) return true;
        string scheme = p[..c];
        return scheme.Equals("file", StringComparison.OrdinalIgnoreCase) || scheme.Equals("res", StringComparison.OrdinalIgnoreCase);
    }
}
