using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

#nullable enable

namespace CanIDelete;

public sealed record Candidate(string Path, string Reason, bool Exact);

public sealed class CandidateIndex
{
    private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly char[] Separators = ['\\', '/'];
    private static readonly Regex CopyTail = new(
        @"(?:[\s_-]+(?:copia|copy)(?:\s*\(\d+\))?|\s*\(\d+\)|[\s_-]+v\d+)$", Opts);
    private static readonly Regex CopyHead = new(@"^(?:copia de|copy of)\s+", Opts);

    private readonly object _gate = new();
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _exact = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _variant = new(StringComparer.Ordinal);

    private readonly record struct Scored(string Path, bool Exact, int Suffix, int Distance);

    public void Add(string file)
    {
        if (string.IsNullOrWhiteSpace(file)) return;
        var name = Path.GetFileName(file);
        if (string.IsNullOrEmpty(name)) return;
        lock (_gate)
        {
            if (!_paths.Add(file)) return;
            Keys(name, out var exact, out var variant);
            if (exact is not null) Bucket(_exact, exact).Add(file);
            if (variant is not null) Bucket(_variant, variant).Add(file);
        }
    }

    public IReadOnlyList<Candidate> Suggest(string missing, string source, int limit = 8)
    {
        if (limit <= 0 || string.IsNullOrWhiteSpace(missing)) return [];
        var wanted = Split(missing);
        if (wanted.Length == 0) return [];
        var origin = Split(source ?? string.Empty);
        Keys(wanted[^1], out var exactKey, out var variantKey);
        var found = new List<Scored>();
        lock (_gate)
        {
            if (exactKey is not null && _exact.TryGetValue(exactKey, out var same))
                Collect(same, true, null);
            if (variantKey is not null && _variant.TryGetValue(variantKey, out var similar))
                Collect(similar, false, exactKey);
        }
        found.Sort(static (a, b) =>
        {
            var c = b.Exact.CompareTo(a.Exact);
            if (c == 0) c = b.Suffix.CompareTo(a.Suffix);
            if (c == 0) c = a.Distance.CompareTo(b.Distance);
            return c != 0 ? c : string.CompareOrdinal(a.Path, b.Path);
        });
        var result = new List<Candidate>(Math.Min(limit, found.Count));
        for (var i = 0; i < found.Count && i < limit; i++)
            result.Add(new Candidate(found[i].Path, Describe(found[i]), found[i].Exact));
        return result;

        void Collect(List<string> paths, bool exact, string? skipExactKey)
        {
            foreach (var path in paths)
            {
                var seg = Split(path);
                if (SameFile(seg, wanted) || (origin.Length > 0 && SameFile(seg, origin))) continue;
                if (skipExactKey is not null)
                {
                    Keys(seg[^1], out var key, out _);
                    if (key == skipExactKey) continue;
                }
                var suffix = 0;
                while (suffix < seg.Length - 1 && suffix < wanted.Length - 1 && Eq(
                    seg[seg.Length - 2 - suffix], wanted[wanted.Length - 2 - suffix])) suffix++;
                var common = 0;
                var max = Math.Min(seg.Length, origin.Length) - 1;
                while (common < max && Eq(seg[common], origin[common])) common++;
                var distance = Math.Max(origin.Length - 1, 0) + seg.Length - 1 - 2 * common;
                found.Add(new Scored(path, exact, suffix, distance));
            }
        }
    }

    private static string Describe(Scored s)
    {
        string folders = s.Suffix switch
        {
            0 => "",
            1 => " · Misma carpeta final",
            _ => $" · Coinciden las últimas {s.Suffix} carpetas"
        };
        return (s.Exact ? "Coincide el nombre" : "Nombre similar y misma extensión") + folders;
    }

    private static void Keys(string name, out string? exact, out string? variant)
    {
        var ext = Path.GetExtension(name);
        var stem = name[..^ext.Length];
        exact = stem.Length > 0 ? name.Normalize(NormalizationForm.FormC).ToUpperInvariant() : null;
        var s = stem;
        while (true)
        {
            var next = CopyTail.Replace(CopyHead.Replace(s, ""), "").Trim();
            if (next == s) break;
            s = next;
        }
        variant = s.Length >= 4 ? ext.ToUpperInvariant() + "|" + Fold(s) : null;
    }

    private static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToUpperInvariant(c));
        return sb.ToString();
    }

    private static List<string> Bucket(Dictionary<string, List<string>> map, string key)
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = [];
        return list;
    }

    private static string[] Split(string path) => Array.FindAll(
        path.Split(Separators, StringSplitOptions.RemoveEmptyEntries), p => p != "." && p != "..");

    private static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool SameFile(string[] a, string[] b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++) if (!Eq(a[i], b[i])) return false;
        return true;
    }
}
