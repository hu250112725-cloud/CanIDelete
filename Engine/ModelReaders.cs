#nullable enable
// CanIDelete - 3D / CAD / rendering resource reference readers.
//
// Supported (lowercase extension with dot): .fbx (ASCII only), .usd (USDA text only), .wrl, .vrml, .iv,
// .pov, .inc, .scad, .pbrt, .rib, .mi, .lux, .lxs, .rad.
// Deliberately NOT supported: .usdc (binary crate), binary .fbx (the caller detects binary), .ass (subtitles),
// .mdl (ambiguous), xml-based formats (handled elsewhere).
//
// Design rules:
//  * Pure text processing. No file, network or process I/O. Nothing is ever executed.
//  * Only string literals that sit in a known grammar position are returned (targeted patterns, no guessing).
//  * Returned values are local relative paths or drive-qualified paths that have a file extension.
//    They are returned as written (relative paths stay relative to the source file directory).
//    Spaces are preserved.
//  * Rejected: URLs, UNC or rooted paths without a drive, values with wildcards or variables
//    ($(x), ${x}, %x%), "<...>" placeholders, and values without an extension.
//
// Known limitations (by design):
//  * Paths built dynamically (POV-Ray concat(), OpenSCAD variables, RenderMan expressions) are ignored.
//  * POV-Ray standard-library includes (colors.inc, ...) are not filtered. They are returned like any local
//    include. The caller is expected to check existence.
//  * OpenSCAD "use <x>" and "include <x>" are treated as local relative files, because that is how local
//    files are written in that language. Library-path lookups (MCAD/...) are returned as relative paths.
//  * Radiance: only "colorpict" pictures are read. "!command" lines are skipped and never run or interpreted.
//    Primitive parsing stops at the first malformed count.
//  * RenderMan: only ReadArchive, Procedural "(Delayed)ReadArchive", MakeTexture-family input files and
//    texture parameters on shader-style directives are read. Display/output names are ignored.
//  * pbrt / LuxRender: Film (output) filenames are ignored. Only input-style directives are read.
//  * FBX ASCII: relative file names win over absolute ones. If an object has no usable relative name, the
//    absolute name (FileName / XRefUrl) is returned. Blender-style "//relative" prefixes are not resolved.
//  * USDA: only "@...@" and "@@@...@@@" asset paths are read. Anonymous layers, URIs and UDIM templates are dropped.
//  * Input longer than 8 MiB characters is truncated. Regular expressions have a timeout, and a timeout
//    returns whatever was found so far.

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace CanIDelete;

internal static class ModelReaders
{
    private const int MaxTextChars = 8 * 1024 * 1024;
    private const int MaxPathChars = 520;
    private const int RegexTimeoutMs = 1000;

    private static readonly char[] PathSeparators = { '\\', '/' };

    private static Regex Rx(string pattern, RegexOptions options = RegexOptions.None)
        => new Regex(pattern, RegexOptions.CultureInvariant | options, TimeSpan.FromMilliseconds(RegexTimeoutMs));

    // Note: \x22 is the double quote character (keeps the raw string literals free of quote characters).

    // FBX ASCII
    private static readonly Regex FbxObjectRx = Rx("""^\s*(?:Video|Texture)\s*:[^{]*\{""");
    private static readonly Regex FbxFileRx = Rx("""^\s*(RelativeFilename|FileName)\s*:\s*\x22([^\x22]{0,1024})\x22""", RegexOptions.IgnoreCase);
    private static readonly Regex FbxXRefRx = Rx("""^\s*P\s*:\s*\x22[^\x22]*\x22\s*,\s*\x22[^\x22]*\x22\s*,\s*\x22XRefUrl\x22\s*,\s*\x22[^\x22]*\x22\s*,\s*\x22([^\x22]{0,1024})\x22""");

    // VRML97 / Open Inventor
    private static readonly Regex VrmlNodeRx = Rx("""\b(?:ImageTexture|Inline)\s*\{([^{}]{0,16384})\}""");
    private static readonly Regex VrmlUrlRx = Rx("""\burl\s*(\[[^\]]{0,16384}\]|\x22[^\x22\r\n]{0,1024}\x22)""");
    private static readonly Regex QuotedRx = Rx("""\x22([^\x22\r\n]{1,1024})\x22""");
    private static readonly Regex InventorNodeRx = Rx("""\bTexture2\s*\{([^{}]{0,16384})\}""");
    private static readonly Regex InventorFileRx = Rx("""\bfilename\s*\x22([^\x22\r\n]{1,1024})\x22""");

    // POV-Ray
    private static readonly Regex PovImageRx = Rx("""\b(?:image_map|bump_map|material_map|height_field|image_pattern)\s*\{\s*(?:gif|tga|iff|ppm|pgm|png|jpeg|jpg|tiff|tif|bmp|exr|hdr|sys|pot)\s+\x22([^\x22\r\n]{1,520})\x22""");
    private static readonly Regex PovIncludeRx = Rx("""#\s*include\s+\x22([^\x22\r\n]{1,520})\x22""");
    private static readonly Regex PovDf3Rx = Rx("""\bdensity_file\s+df3\s+\x22([^\x22\r\n]{1,520})\x22""");

    // OpenSCAD
    private static readonly Regex ScadCallRx = Rx("""\b(?:import|import_stl|import_dxf|import_off|surface)\s*\(""");
    private static readonly Regex ScadUseRx = Rx("""\b(?:use|include)\s*<([^<>\r\n]{1,520})>""");
    private static readonly Regex ScadFileArgRx = Rx("""\bfile(?:name)?\s*=\s*\x22([^\x22\r\n]{1,520})\x22""");
    private static readonly Regex ScadFirstArgRx = Rx("""^\s*\x22([^\x22\r\n]{1,520})\x22""");

    // mental ray
    private static readonly Regex MiTextureRx = Rx("""\b(?:color|scalar|vector)\s+(?:local\s+)?texture\s+\x22[^\x22\r\n]*\x22\s+(?:local\s+)?\x22([^\x22\r\n]{1,520})\x22""");
    private static readonly Regex MiIncludeRx = Rx("""\$\s*include\s+\x22([^\x22\r\n]{1,520})\x22""");

    private sealed class DirectiveSpec
    {
        public DirectiveSpec(HashSet<string> firstString, HashSet<string> paramDirectives, HashSet<string> paramNames, bool proceduralArchive)
        {
            FirstString = firstString;
            ParamDirectives = paramDirectives;
            ParamNames = paramNames;
            ProceduralArchive = proceduralArchive;
        }

        /// <summary>Directives whose first string argument is an input file.</summary>
        public HashSet<string> FirstString { get; }

        /// <summary>Directives whose parameter list may contain file parameters.</summary>
        public HashSet<string> ParamDirectives { get; }

        /// <summary>Parameter names (last word of the declaration) that hold input files.</summary>
        public HashSet<string> ParamNames { get; }

        /// <summary>RenderMan: Procedural "DelayedReadArchive" [file].</summary>
        public bool ProceduralArchive { get; }
    }

    private static readonly DirectiveSpec PbrtSpec = new DirectiveSpec(
        new HashSet<string>(StringComparer.Ordinal) { "Include", "Import" },
        new HashSet<string>(StringComparer.Ordinal) { "Texture", "LightSource", "AreaLightSource", "Shape", "Material", "MakeNamedMaterial", "MakeNamedMedium", "Camera" },
        new HashSet<string>(StringComparer.Ordinal) { "filename", "mapname", "lensfile" },
        false);

    private static readonly DirectiveSpec LuxSpec = new DirectiveSpec(
        new HashSet<string>(StringComparer.Ordinal) { "Include" },
        new HashSet<string>(StringComparer.Ordinal) { "Texture", "LightSource", "AreaLightSource", "Shape", "Material", "MakeNamedMaterial", "Volume", "MakeNamedVolume" },
        new HashSet<string>(StringComparer.Ordinal) { "filename", "mapname" },
        false);

    private static readonly DirectiveSpec RibSpec = new DirectiveSpec(
        new HashSet<string>(StringComparer.Ordinal) { "ReadArchive", "MakeTexture", "MakeLatLongEnvironment" },
        new HashSet<string>(StringComparer.Ordinal) { "Surface", "Displacement", "LightSource", "Atmosphere", "Interior", "Exterior", "Bxdf", "Pattern", "Light", "Displace" },
        new HashSet<string>(StringComparer.Ordinal) { "texturename", "mapname", "filename" },
        true);

    /// <summary>
    /// Extracts concrete local file references from the given text. Performs no I/O.
    /// </summary>
    /// <param name="ext">Lowercase extension including the dot.</param>
    /// <param name="text">Already decoded text (max 8 MiB).</param>
    public static IEnumerable<string> Parse(string ext, string text)
    {
        if (string.IsNullOrEmpty(ext) || string.IsNullOrEmpty(text))
        {
            return Array.Empty<string>();
        }

        if (text.Length > MaxTextChars)
        {
            text = text.Substring(0, MaxTextChars);
        }

        Sink sink = new Sink();
        try
        {
            switch (ext.ToLowerInvariant())
            {
                case ".fbx":
                    ParseFbx(text, sink);
                    break;
                case ".usd":
                    ParseUsda(text, sink);
                    break;
                case ".wrl":
                case ".vrml":
                    ParseVrml(text, sink);
                    break;
                case ".iv":
                    ParseInventor(text, sink);
                    break;
                case ".pov":
                case ".inc":
                    ParsePov(text, sink);
                    break;
                case ".scad":
                    ParseScad(text, sink);
                    break;
                case ".pbrt":
                    ScanDirectives(text, PbrtSpec, sink);
                    break;
                case ".rib":
                    ScanDirectives(text, RibSpec, sink);
                    break;
                case ".lux":
                case ".lxs":
                    ScanDirectives(text, LuxSpec, sink);
                    break;
                case ".mi":
                    ParseMentalRay(text, sink);
                    break;
                case ".rad":
                    ParseRadiance(text, sink);
                    break;
                default:
                    break;
            }
        }
        catch (RegexMatchTimeoutException e) { throw new System.IO.InvalidDataException("Tiempo de lectura de escena agotado.", e); }

        return sink.Items;
    }

    private sealed class Sink
    {
        private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public List<string> Items { get; } = new List<string>();

        /// <summary>Adds a raw value if it is a valid concrete local path. Returns true when valid (even if duplicate).</summary>
        public bool Add(string? raw)
        {
            string? path = NormalizePath(raw);
            if (path is null)
            {
                return false;
            }

            if (_seen.Add(path))
            {
                Items.Add(path);
            }

            return true;
        }
    }

    /// <summary>Returns the trimmed path when it is a concrete relative or drive-qualified path with an extension.</summary>
    private static string? NormalizePath(string? raw)
    {
        if (raw is null)
        {
            return null;
        }

        string p = raw.Trim();
        if (p.Length < 3 || p.Length > MaxPathChars)
        {
            return null;
        }

        if (p[0] == '/' || p[0] == '\\')
        {
            return null; // rooted without drive, UNC, or protocol-relative
        }

        foreach (char c in p)
        {
            if (c < ' ')
            {
                return null;
            }

            switch (c)
            {
                case '<':
                case '>':
                case '*':
                case '?':
                case '|':
                case '"':
                case '%':
                    return null; // globbing, placeholders, variables, invalid file name characters
            }
        }

        if (p.Contains("${", StringComparison.Ordinal) || p.Contains("$(", StringComparison.Ordinal))
        {
            return null;
        }

        int colon = p.IndexOf(':');
        if (colon >= 0)
        {
            // Only "X:\" or "X:/" drive prefixes are accepted. Everything else (URLs, anon:, C:file) is not.
            bool drive = colon == 1
                && char.IsAsciiLetter(p[0])
                && p.Length >= 4
                && (p[2] == '\\' || p[2] == '/')
                && p.IndexOf(':', 2) < 0;
            if (!drive)
            {
                return null;
            }
        }

        int sep = p.LastIndexOfAny(PathSeparators);
        string name = p.Substring(sep + 1);
        int dot = name.LastIndexOf('.');
        if (dot < 1 || dot == name.Length - 1)
        {
            return null;
        }

        int extLen = name.Length - dot - 1;
        if (extLen > 16)
        {
            return null;
        }

        for (int i = dot + 1; i < name.Length; i++)
        {
            if (!char.IsAsciiLetterOrDigit(name[i]))
            {
                return null;
            }
        }

        return p;
    }

    /// <summary>Collapses \\ to \ and \" to " (escaping used by FBX, VRML, POV-Ray, OpenSCAD, pbrt, RIB strings).</summary>
    private static string Unescape(string s)
    {
        if (s.IndexOf('\\') < 0)
        {
            return s;
        }

        StringBuilder sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < s.Length && (s[i + 1] == '\\' || s[i + 1] == '"'))
            {
                sb.Append(s[i + 1]);
                i++;
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Removes comments while keeping line structure. Quote aware: string state resets at each newline.
    /// </summary>
    private static string StripComments(string text, bool hash, bool slashes, bool semicolon, bool backslashEscapes)
    {
        int n = text.Length;
        StringBuilder sb = new StringBuilder(n);
        bool inString = false;

        for (int i = 0; i < n; i++)
        {
            char c = text[i];

            if (c == '\n')
            {
                inString = false;
                sb.Append(c);
                continue;
            }

            if (inString)
            {
                sb.Append(c);
                if (c == '\\' && backslashEscapes && i + 1 < n && text[i + 1] != '\n' && text[i + 1] != '\r')
                {
                    i++;
                    sb.Append(text[i]);
                }
                else if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (c == '"')
            {
                inString = true;
                sb.Append(c);
                continue;
            }

            if ((hash && c == '#')
                || (semicolon && c == ';')
                || (slashes && c == '/' && i + 1 < n && text[i + 1] == '/'))
            {
                while (i + 1 < n && text[i + 1] != '\n')
                {
                    i++;
                }

                continue;
            }

            if (slashes && c == '/' && i + 1 < n && text[i + 1] == '*')
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                int stop = end < 0 ? n : end + 2;
                for (int j = i; j < stop; j++)
                {
                    if (text[j] == '\n')
                    {
                        sb.Append('\n');
                    }
                }

                sb.Append(' ');
                i = stop - 1;
                continue;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    private static int EndOfLine(string text, int from)
    {
        int e = text.IndexOf('\n', from);
        return e < 0 ? text.Length : e;
    }

    private static void ParseFbx(string text, Sink sink)
    {
        if (text.StartsWith("Kaydara FBX Binary", StringComparison.Ordinal))
        {
            return; // binary is detected by the caller; never parse it here
        }

        string src = StripComments(text, false, false, true, false);
        int depth = 0;
        int objDepth = -1;
        List<string>? relative = null, other = null;
        bool packed = false;
        var external = new List<(List<string> Relative,List<string> Absolute)>();
        var embedded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void FinishObject()
        {
            if (packed)
            {
                foreach (string value in relative!) embedded.Add(value.Replace('\\','/'));
                foreach (string value in other!) embedded.Add(value.Replace('\\','/'));
            }
            else external.Add((relative!,other!));
            packed = false;
        }


        foreach (ReadOnlySpan<char> line in src.AsSpan().EnumerateLines())
        {
            if (objDepth < 0)
            {
                ReadOnlySpan<char> t = line.TrimStart();
                if ((t.StartsWith("Video", StringComparison.Ordinal) || t.StartsWith("Texture", StringComparison.Ordinal))
                    && FbxObjectRx.IsMatch(line))
                {
                    objDepth = depth;
                    relative = new List<string>();
                    other = new List<string>();
                }
            }
            else if (line.TrimStart().StartsWith("Content:", StringComparison.Ordinal))
            {
                var payload = line.TrimStart()[8..].Trim();
                packed |= payload.Length != 0 && !payload.SequenceEqual("\"\"");
            }
            else if (line.IndexOf(':') >= 0
                && (line.Contains("ilename", StringComparison.Ordinal) || line.Contains("XRefUrl", StringComparison.Ordinal)))
            {
                string s = line.ToString();
                Match m = FbxFileRx.Match(s);
                if (m.Success)
                {
                    bool isRelative = string.Equals(m.Groups[1].Value, "RelativeFilename", StringComparison.OrdinalIgnoreCase);
                    (isRelative ? relative : other)!.Add(m.Groups[2].Value);
                }
                else
                {
                    m = FbxXRefRx.Match(s);
                    if (m.Success)
                    {
                        other!.Add(m.Groups[1].Value);
                    }
                }
            }

            depth += BraceDelta(line);
            if (depth < 0)
            {
                depth = 0;
            }

            if (objDepth >= 0 && depth <= objDepth)
            {
                FinishObject();
                objDepth = -1;
                relative = null;
                other = null;
            }
        }

        if (objDepth >= 0)
        {
            FinishObject();
        }
        foreach (var item in external)
        {
            if (item.Relative.Exists(v => embedded.Contains(v.Replace('\\','/'))) ||
                item.Absolute.Exists(v => embedded.Contains(v.Replace('\\','/')))) continue;
            FlushFbxObject(item.Relative,item.Absolute,sink);
        }
    }

    /// <summary>Prefers relative names. Absolute names (FileName, XRefUrl) are used only when no relative name is valid.</summary>
    private static void FlushFbxObject(List<string> relative, List<string> other, Sink sink)
    {
        bool added = false;
        foreach (string r in relative)
        {
            if (sink.Add(Unescape(r)))
            {
                added = true;
            }
        }

        if (added)
        {
            return;
        }

        foreach (string o in other)
        {
            sink.Add(Unescape(o));
        }
    }

    private static int BraceDelta(ReadOnlySpan<char> line)
    {
        int delta = 0;
        bool inString = false;
        foreach (char c in line)
        {
            if (c == '"')
            {
                inString = !inString;
            }
            else if (!inString)
            {
                if (c == '{')
                {
                    delta++;
                }
                else if (c == '}')
                {
                    delta--;
                }
            }
        }

        return delta;
    }

    private static void ParseUsda(string text, Sink sink)
    {
        ReadOnlySpan<char> head = text.AsSpan().TrimStart('\uFEFF').TrimStart();
        if (!head.StartsWith("#usda", StringComparison.Ordinal))
        {
            return; // USDC (binary crate) or unknown content
        }

        int n = text.Length;
        int i = 0;
        while (i < n)
        {
            char c = text[i];
            switch (c)
            {
                case '#':
                    i = EndOfLine(text, i);
                    break;
                case '"':
                case '\'':
                    i = SkipUsdString(text, i);
                    break;
                case '@':
                    i = ReadUsdAssetPath(text, i, sink);
                    break;
                default:
                    i++;
                    break;
            }
        }
    }

    private static int SkipUsdString(string text, int i)
    {
        int n = text.Length;
        char q = text[i];
        if (i + 2 < n && text[i + 1] == q && text[i + 2] == q)
        {
            int j = i + 3;
            while (j < n)
            {
                if (text[j] == '\\')
                {
                    j += 2;
                }
                else if (text[j] == q && j + 2 < n && text[j + 1] == q && text[j + 2] == q)
                {
                    return j + 3;
                }
                else
                {
                    j++;
                }
            }

            return n;
        }

        int k = i + 1;
        while (k < n && text[k] != '\n')
        {
            if (text[k] == '\\')
            {
                k += 2;
            }
            else if (text[k] == q)
            {
                return k + 1;
            }
            else
            {
                k++;
            }
        }

        return Math.Min(k, n);
    }

    private static int ReadUsdAssetPath(string text, int i, Sink sink)
    {
        int n = text.Length;
        if (i + 2 < n && text[i + 1] == '@' && text[i + 2] == '@')
        {
            int from = i + 3;
            while (from < n)
            {
                int end = text.IndexOf("@@@", from, StringComparison.Ordinal);
                if (end < 0)
                {
                    return n;
                }

                if (end > 0 && text[end - 1] == '\\')
                {
                    from = end + 3;
                    continue;
                }

                sink.Add(text.Substring(i + 3, end - (i + 3)));
                return end + 3;
            }

            return n;
        }

        int j = i + 1;
        while (j < n && text[j] != '@' && text[j] != '\n')
        {
            j++;
        }

        if (j < n && text[j] == '@')
        {
            sink.Add(text.Substring(i + 1, j - i - 1));
            return j + 1;
        }

        return i + 1;
    }

    private static void ParseVrml(string text, Sink sink)
    {
        string s = StripComments(text, true, false, false, true);
        foreach (Match node in VrmlNodeRx.Matches(s))
        {
            foreach (Match url in VrmlUrlRx.Matches(node.Groups[1].Value))
            {
                foreach (Match q in QuotedRx.Matches(url.Groups[1].Value))
                {
                    sink.Add(Unescape(q.Groups[1].Value));
                }
            }
        }
    }

    private static void ParseInventor(string text, Sink sink)
    {
        string s = StripComments(text, true, false, false, true);
        foreach (Match node in InventorNodeRx.Matches(s))
        {
            foreach (Match f in InventorFileRx.Matches(node.Groups[1].Value))
            {
                sink.Add(Unescape(f.Groups[1].Value));
            }
        }
    }

    private static void ParsePov(string text, Sink sink)
    {
        string s = StripComments(text, false, true, false, true);
        foreach (Match m in PovIncludeRx.Matches(s))
        {
            sink.Add(Unescape(m.Groups[1].Value));
        }

        foreach (Match m in PovImageRx.Matches(s))
        {
            sink.Add(Unescape(m.Groups[1].Value));
        }

        foreach (Match m in PovDf3Rx.Matches(s))
        {
            sink.Add(Unescape(m.Groups[1].Value));
        }
    }

    private static void ParseScad(string text, Sink sink)
    {
        string s = StripComments(text, false, true, false, true);

        foreach (Match m in ScadUseRx.Matches(s))
        {
            sink.Add(m.Groups[1].Value);
        }

        foreach (Match call in ScadCallRx.Matches(s))
        {
            string? args = ReadBalancedArgs(s, call.Index + call.Length - 1);
            if (args is null)
            {
                continue;
            }

            Match named = ScadFileArgRx.Match(args);
            if (named.Success)
            {
                sink.Add(Unescape(named.Groups[1].Value));
                continue;
            }

            Match first = ScadFirstArgRx.Match(args);
            if (first.Success)
            {
                sink.Add(Unescape(first.Groups[1].Value));
            }
        }
    }

    /// <summary>Returns the text between the '(' at openIndex and its matching ')' (bounded, quote aware).</summary>
    private static string? ReadBalancedArgs(string s, int openIndex)
    {
        const int maxLen = 4096;
        int depth = 0;
        bool inString = false;
        int limit = Math.Min(s.Length, openIndex + maxLen);

        for (int i = openIndex; i < limit; i++)
        {
            char c = s[i];
            if (inString)
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == '"' || c == '\n')
                {
                    inString = false;
                }

                continue;
            }

            if (c == '"')
            {
                inString = true;
            }
            else if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth--;
                if (depth == 0)
                {
                    return s.Substring(openIndex + 1, i - openIndex - 1);
                }
            }
        }

        return null;
    }

    private static void ParseMentalRay(string text, Sink sink)
    {
        string s = StripComments(text, true, false, false, false);
        foreach (Match m in MiTextureRx.Matches(s))
        {
            sink.Add(Unescape(m.Groups[1].Value));
        }

        foreach (Match m in MiIncludeRx.Matches(s))
        {
            sink.Add(Unescape(m.Groups[1].Value));
        }
    }

    /// <summary>
    /// Streaming scanner for "Directive "string" "type name" [ value ]" style formats.
    /// A directive is a bare word starting with an uppercase letter. Strings follow it.
    /// Comments start with '#'. No token list is built (scene files can be very large).
    /// </summary>
    private static void ScanDirectives(string text, DirectiveSpec spec, Sink sink)
    {
        int n = text.Length;
        int i = 0;
        string directive = string.Empty;
        int strCount = 0;
        bool expectValue = false;
        bool procArchive = false;

        while (i < n)
        {
            char c = text[i];

            if (c == '#')
            {
                i = EndOfLine(text, i);
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '[')
            {
                i++;
                continue;
            }

            if (c == ']')
            {
                expectValue = false;
                i++;
                continue;
            }

            if (c == '"')
            {
                int start = i + 1;
                int j = start;
                while (j < n)
                {
                    char d = text[j];
                    if (d == '\n' || d == '"')
                    {
                        break;
                    }

                    if (d == '\\' && j + 1 < n && text[j + 1] != '\n')
                    {
                        j += 2;
                        continue;
                    }

                    j++;
                }

                if (j >= n || text[j] != '"')
                {
                    i = Math.Min(j, n); // unterminated string: drop the rest of the line
                    continue;
                }

                string s = text.Substring(start, j - start);
                i = j + 1;
                strCount++;

                if (expectValue)
                {
                    expectValue = false;
                    sink.Add(Unescape(s));
                    continue;
                }

                if (strCount == 1 && spec.FirstString.Contains(directive))
                {
                    sink.Add(Unescape(s));
                    continue;
                }

                if (spec.ProceduralArchive && directive == "Procedural")
                {
                    if (strCount == 1)
                    {
                        procArchive = s == "DelayedReadArchive" || s == "ReadArchive";
                    }
                    else if (strCount == 2 && procArchive)
                    {
                        sink.Add(Unescape(s));
                    }

                    continue;
                }

                if (spec.ParamDirectives.Contains(directive) && IsFileParam(s, spec.ParamNames))
                {
                    expectValue = true;
                }

                continue;
            }

            // bare word (directive, number, true/false, ...)
            int st = i;
            while (i < n)
            {
                char d = text[i];
                if (char.IsWhiteSpace(d) || d == '"' || d == '[' || d == ']' || d == '#')
                {
                    break;
                }

                i++;
            }

            if (i == st)
            {
                i++; // safety
                continue;
            }

            expectValue = false;
            if (char.IsAsciiLetterUpper(text[st]))
            {
                directive = text.Substring(st, i - st);
                strCount = 0;
                procArchive = false;
            }
        }
    }

    private static bool IsFileParam(string decl, HashSet<string> names)
    {
        if (decl.Length < 9 || decl.Length > 128 || !decl.Contains("string", StringComparison.Ordinal))
        {
            return false;
        }

        string[] parts = decl.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && parts[^2] == "string" && names.Contains(parts[^1]);
    }

    private static void ParseRadiance(string text, Sink sink)
    {
        RadTokenizer tk = new RadTokenizer(text);

        // Primitive grammar: modifier type identifier, then three counted argument lists
        // (string args, integer args, real args). Exception: alias has one extra token.
        while (tk.Next(out _))
        {
            if (!tk.Next(out string type) || !tk.Next(out _))
            {
                return;
            }

            if (type == "alias")
            {
                if (!tk.Next(out _))
                {
                    return;
                }

                continue;
            }

            if (!TryReadCount(tk, out int stringArgs))
            {
                return;
            }

            string? pictureFile = null;
            for (int k = 0; k < stringArgs; k++)
            {
                if (!tk.Next(out string arg))
                {
                    return;
                }

                if (k == 3)
                {
                    pictureFile = arg; // colorpict: rfunc gfunc bfunc pfile funcfile u v ...
                }
            }

            if (type == "colorpict" && pictureFile is not null)
            {
                sink.Add(pictureFile);
            }

            for (int list = 0; list < 2; list++)
            {
                if (!TryReadCount(tk, out int count))
                {
                    return;
                }

                for (int k = 0; k < count; k++)
                {
                    if (!tk.Next(out _))
                    {
                        return;
                    }
                }
            }
        }
    }

    private static bool TryReadCount(RadTokenizer tk, out int count)
    {
        count = 0;
        if (!tk.Next(out string t))
        {
            return false;
        }

        return int.TryParse(t, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out count)
            && count <= 1_000_000;
    }

    /// <summary>Lazy whitespace tokenizer. Skips '#' comments and "!command" lines (never interpreted or run).</summary>
    private sealed class RadTokenizer
    {
        private readonly string _t;
        private int _i;

        public RadTokenizer(string text)
        {
            _t = text;
        }

        public bool Next(out string token)
        {
            int n = _t.Length;
            while (_i < n)
            {
                char c = _t[_i];
                if (char.IsWhiteSpace(c))
                {
                    _i++;
                    continue;
                }

                if (c == '#')
                {
                    _i = EndOfLine(_t, _i);
                    continue;
                }

                if (c == '!' && AtLineStart())
                {
                    SkipCommandLine();
                    continue;
                }

                if (c == '"')
                {
                    int j = _i + 1;
                    while (j < n && _t[j] != '"' && _t[j] != '\n')
                    {
                        j++;
                    }

                    if (j < n && _t[j] == '"')
                    {
                        token = _t.Substring(_i + 1, j - _i - 1);
                        _i = j + 1;
                        return true;
                    }
                }

                int st = _i;
                while (_i < n && !char.IsWhiteSpace(_t[_i]))
                {
                    _i++;
                }

                token = _t.Substring(st, _i - st);
                return true;
            }

            token = string.Empty;
            return false;
        }

        private bool AtLineStart()
        {
            for (int k = _i - 1; k >= 0; k--)
            {
                char c = _t[k];
                if (c == '\n')
                {
                    return true;
                }

                if (c != ' ' && c != '\t' && c != '\r')
                {
                    return false;
                }
            }

            return true;
        }

        private void SkipCommandLine()
        {
            int n = _t.Length;
            while (_i < n)
            {
                int e = _t.IndexOf('\n', _i);
                int end = e < 0 ? n : e;
                int last = end - 1;
                if (last >= _i && _t[last] == '\r')
                {
                    last--;
                }

                bool continued = last >= _i && _t[last] == '\\';
                _i = e < 0 ? n : e + 1;
                if (!continued)
                {
                    break;
                }
            }
        }
    }

}
