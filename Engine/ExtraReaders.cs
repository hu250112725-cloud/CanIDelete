namespace CanIDelete;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

internal static class ExtraReaders
{
    private const long MaxBytes = 8L * 1024 * 1024;
    private const int MaxLine = 4096, MaxItems = 5000, MaxPath = 1024;
    private const string Dq = @"""([^""\r\n]+)""";
    private const string Str = @"(?:""([^""\r\n]+)""|'([^'\r\n]+)')";
    private static readonly char[] Bad = "*?<>|\"$%{}\0\r\n\t".ToCharArray();

    // Motor lineal (NonBacktracking) con tiempo límite: sin retroceso catastrófico.
    private static Regex R(string p, bool ic = false) =>
        new(p, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | (ic ? RegexOptions.IgnoreCase : 0), TimeSpan.FromSeconds(1));

    private sealed record Rule(Regex R, bool Rooted = false, bool Multi = false);
    private sealed record Lang(Rule[] Rules, string[] Comment, string Open = "", string Close = "");

    private static readonly Regex StrAll = R(@"@?""([^""\r\n]+)""");
    private static readonly Regex GoEmbed = R(@"^//go:embed\s+(?:""([^""\s]+)""|`([^`\s]+)`|([^\s""`*?\[]+))$");
    private static readonly Dictionary<string, Lang> Langs = Build();

    private static Dictionary<string, Lang> Build()
    {
        var d = new Dictionary<string, Lang>(StringComparer.OrdinalIgnoreCase);
        void Add(string exts, Lang l) { foreach (var e in exts.Split(' ')) d[e] = l; }
        string[] sl = ["//"];
        var cs = new Rule(R(@"\b(?:File\.(?:ReadAll(?:Text|Bytes|Lines)(?:Async)?|ReadLines(?:Async)?|OpenRead|OpenText|Open)|new\s+(?:FileStream|StreamReader|FileInfo))\s*\(\s*@?" + Dq + @"\s*[,)]"));
        // .pbxproj se omite: sus rutas dependen del árbol de grupos y no son fiables.
        Add(".go", new Lang([], sl, "/*", "*/"));
        Add(".rs", new Lang([new Rule(R(@"\binclude(?:_str|_bytes)?!\s*\(\s*" + Dq + @"\s*\)")), new Rule(R(@"^#\[path\s*=\s*" + Dq + @"\s*\]"))], sl, "/*", "*/"));
        Add(".zig", new Lang([new Rule(R(@"@embedFile\(\s*" + Dq + @"\s*\)")), new Rule(R(@"@import\(\s*""([^""\r\n]+\.[A-Za-z0-9]+)""\s*\)"))], sl));
        Add(".dart", new Lang([new Rule(R(@"^(?:import|export|part)\s+r?" + Str))], sl, "/*", "*/"));
        Add(".java .kt .kts", new Lang([new Rule(R(@"\b(?:File(?:InputStream|Reader)?|Paths\.get|Path\.of)\s*\(\s*" + Dq + @"\s*\)"))], sl, "/*", "*/"));
        Add(".cs .csx", new Lang([cs, new Rule(R(@"^#load\s+@?" + Dq))], sl, "/*", "*/"));
        Add(".fs .fsx", new Lang([cs, new Rule(R(@"^#load\s+(.+)$"), Multi: true)], sl, "(*", "*)"));
        Add(".vb .vbs", new Lang([new Rule(R(@"\bFile\.(?:ReadAll(?:Text|Bytes|Lines)|OpenRead|OpenText)\s*\(\s*" + Dq + @"\s*[,)]", true)),
            new Rule(R(@"\bOpen\s+" + Dq + @"\s+For\s+(?:Input|Binary|Random)\b", true)),
            new Rule(R(@"\bOpenTextFile\s*\(\s*" + Dq, true))], ["'", "REM "]));
        Add(".ps1 .psm1 .psd1", new Lang([new Rule(R(@"^\.\s+(?:""([^""\r\n]+)""|'([^'\r\n]+)'|([^\s;|&""'#(){}]+))", true)),
            new Rule(R(@"\bGet-Content\s+(?:-(?:Literal)?Path\s+)?" + Str, true), Rooted: true)], ["#"], "<#", "#>"));
        Add(".hh", new Lang([new Rule(R(@"^#\s*include\s+""([^""\r\n]+)"""))], sl, "/*", "*/"));
        return d;
    }

    public static bool Supports(string ext) =>
        !string.IsNullOrWhiteSpace(ext) && Langs.ContainsKey(ext.StartsWith('.') ? ext : "." + ext);

    public static IEnumerable<string> Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("La ruta no puede estar vacía.", nameof(path));
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (!Langs.TryGetValue(ext, out var lang)) throw new NotSupportedException($"Extensión no compatible: '{ext}'.");
        var ps = ext is ".ps1" or ".psm1" or ".psd1";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists) throw new FileNotFoundException($"No se encontró el archivo: {path}", path);
            if (fi.Length > MaxBytes) throw new InvalidDataException($"El archivo supera el límite de {MaxBytes / 1024 / 1024} MiB: {path}");
            using var reader = new StreamReader(fi.FullName, Encoding.UTF8, true);
            bool inBlock = false;
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if (line.Length > MaxLine) continue;
                var t = line.Trim();
                if (!inBlock && ext == ".go" && GoEmbed.Match(t) is { Success: true } g)
                {
                    Emit(g.Groups.Cast<Group>().Skip(1).First(x => x.Success).Value, false, ps, seen, result);
                    continue;
                }
                if (lang.Open.Length > 0)
                {
                    if (inBlock)
                    {
                        var e = t.IndexOf(lang.Close, StringComparison.Ordinal);
                        if (e < 0) continue;
                        inBlock = false;
                        t = t[(e + lang.Close.Length)..].Trim();
                    }
                    if (t.StartsWith(lang.Open, StringComparison.Ordinal))
                    {
                        if (!t.Contains(lang.Close, StringComparison.Ordinal)) inBlock = true;
                        continue;
                    }
                }
                if (t.Length == 0 || lang.Comment.Any(c => t.StartsWith(c, StringComparison.OrdinalIgnoreCase))) continue;
                foreach (var rule in lang.Rules)
                    foreach (Match m in rule.R.Matches(t))
                    {
                        var grp = m.Groups.Cast<Group>().Skip(1).FirstOrDefault(x => x.Success);
                        if (grp is null) continue;
                        var raws = rule.Multi ? StrAll.Matches(grp.Value).Select(x => x.Groups[1].Value) : new[] { grp.Value };
                        foreach (var raw in raws) Emit(raw, rule.Rooted, ps, seen, result);
                    }
            }
        }
        catch (Exception e) when ((e is IOException and not FileNotFoundException) || e is UnauthorizedAccessException || e is RegexMatchTimeoutException)
        {
            throw new IOException($"No se pudo analizar '{path}': {e.Message}", e);
        }
        return result;
    }

    private static void Emit(string raw, bool rooted, bool ps, HashSet<string> seen, List<string> result)
    {
        if (rooted && !(raw.StartsWith("$PSScriptRoot", StringComparison.OrdinalIgnoreCase) ||
                        raw.StartsWith("${PSScriptRoot}", StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(raw))) return;
        var c = Clean(raw, ps);
        if (c is not null && seen.Add(c)) result.Add(c);
        if (result.Count > MaxItems) throw new InvalidDataException("Demasiadas rutas en el archivo.");
    }

    // Devuelve null si la ruta es dinámica, de red, URL, glob o paquete (no es una referencia local explícita).
    private static string? Clean(string raw, bool ps)
    {
        var s = raw.Trim();
        if (s.StartsWith(@"\\", StringComparison.Ordinal) || s.StartsWith("//", StringComparison.Ordinal)) return null;
        if (s.StartsWith("file:///", StringComparison.OrdinalIgnoreCase)) s = s.Length > 9 && s[9] == ':' ? s[8..] : s[7..];
        if (ps)
            foreach (var p in new[] { "${PSScriptRoot}", "$PSScriptRoot" })
                if (s.StartsWith(p, StringComparison.OrdinalIgnoreCase)) { s = s[p.Length..].TrimStart('\\', '/'); break; }
        if (!ps) s = s.Replace(@"\\", @"\");
        if (s.Length == 0 || s.Length > MaxPath || s.Contains("://", StringComparison.Ordinal) || s.IndexOfAny(Bad) >= 0) return null;
        var colon = s.IndexOf(':');
        return colon >= 0 && colon != 1 ? null : s;
    }
}
