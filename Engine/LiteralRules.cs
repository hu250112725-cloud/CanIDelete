using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace CanIDelete;

// Bounded per-line grammars. No macro expansion, environment lookup or execution.
internal static class LiteralRules
{
    static readonly Dictionary<string,Regex> Rules = Init();
    static Dictionary<string,Regex> Init()
    {
        var rules = new Dictionary<string,Regex>(StringComparer.OrdinalIgnoreCase);
        void Add(string exts,string pattern,bool ignoreCase = false)
        {
            var regex = new Regex(pattern,RegexOptions.NonBacktracking | RegexOptions.CultureInvariant |
                (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None),TimeSpan.FromMilliseconds(400));
            foreach (string ext in exts.Split(' ')) rules.Add(ext,regex);
        }
        Add(".bat .cmd", """^@?\s*call\s+[\x22']?(?:%~dp0)?(?<p>[^\x22'&|<>\r\n]+?)(?:[\x22']|$)""", true);
        Add(".iss", """^(?:#\s*include\s+|Source\s*:\s*)[\x22']?(?<p>[^;\x22'\r\n]+)""", true);
        Add(".nsi .nsh", """^(?:!include|File)\s+(?:/(?:nonfatal|a|r)\s+)*[\x22']?(?<p>[^;\x22'\r\n]+)""", true);
        Add(".ahk .ahk2", """^(?:#Include(?:Again)?|FileInstall)\s*,?\s*(?:\*i\s+)?[\x22']?(?<p>[^;,\x22'<>\r\n]+)""", true);
        Add(".au3", """^(?:#include\s+|FileInstall\s*\(\s*)[\x22'](?<p>[^\x22']+)[\x22']""", true);
        Add(".rc .rc2 .rcinc", """^(?:#\s*include|[\w.-]+\s+(?:ICON|BITMAP|RCDATA|CURSOR|HTML|PNG|WAVE|FONT))\s+\x22(?<p>[^\x22]+)\x22""", true);
        Add(".dpr .dpk .pas .pp .lpr", """(?:\{\$(?:R|I|RESOURCE|INCLUDE)\s+['\x22]?(?<p>[^}'\x22]+)['\x22]?\s*\}|\bin\s+'(?<p>[^']+)')""", true);
        Add(".pro .pri .prf", """^(?:include\s*\(\s*|(?:SOURCES|HEADERS|RESOURCES|FORMS|DISTFILES|TRANSLATIONS)\s*\+?=\s*)[\x22']?(?<p>[^)\x22'#\s]+)""");
        Add(".mk .mak .make", """^-?(?:include|sinclude)\s+[\x22']?(?<p>[^\x22'#\s]+)""");
        Add(".gradle", """^apply\s+from\s*:\s*[\x22'](?<p>[^\x22']+)[\x22']""");
        Add(".cmake.in", """^(?:include|configure_file)\s*\(\s*[\x22']?(?<p>[^\x22')\s]+)""", true);
        Add(".texi .texinfo", """^@include\s+(?<p>.+)$""");
        Add(".pl .pm .t", """\b(?:require|do)\s+[\x22'](?<p>[^\x22']+)[\x22']""");
        Add(".jl", """\b(?:include|read)\s*\(\s*\x22(?<p>[^\x22]+)\x22""");
        Add(".ex .exs", """\b(?:Code\.(?:require_file|load_file)|File\.read!?)\s*\(?\s*\x22(?<p>[^\x22]+)\x22""");
        Add(".hs .lhs", """^>?\s*#\s*include\s+\x22(?<p>[^\x22]+)\x22""");
        Add(".erl .hrl", """^-include\s*\(\s*\x22(?<p>[^\x22]+)\x22""");
        Add(".clj .cljs .cljc", """\((?:load-file|slurp)\s+\x22(?<p>[^\x22]+)\x22""");
        Add(".lisp .lsp .cl .scm .ss .rkt", """\((?:load|require|include|open)\s+\x22(?<p>[^\x22]+)\x22""", true);
        Add(".ml .mli", """^#(?:use|load)\s+\x22(?<p>[^\x22]+)\x22""");
        Add(".tcl .tk", """^source\s+(?:-encoding\s+\S+\s+)?[\x22{]?(?<p>[^\x22};]+)""");
        Add(".coffee .litcoffee", """\b(?:require\s*\(?|import(?:\s+[^'\x22]+\s+from)?)\s*[\x22'](?<p>\.\.?/[^'\x22]+)[\x22']""");
        Add(".groovy .gvy", """\b(?:new\s+File|evaluate)\s*\(\s*[\x22'](?<p>[^'\x22]+)[\x22']""");
        Add(".scala", """\b(?:Source\.fromFile|new\s+File)\s*\(\s*\x22(?<p>[^\x22]+)\x22""");
        Add(".swift", """\bURL\s*\(\s*fileURLWithPath\s*:\s*\x22(?<p>[^\x22]+)\x22""");
        Add(".nim .nims", """\b(?:staticRead|readFile|include)\s*\(?\s*\x22(?<p>[^\x22]+)\x22""");
        Add(".m", """(?:^#\s*(?:import|include)\s+|\b(?:imread|load|audioread)\s*\(\s*)[\x22'](?<p>[^'\x22]+)[\x22']""");
        Add(".v .vh .sv .svh", """^\x60include\s+\x22(?<p>[^\x22]+)\x22""");
        Add(".asm .s .nasm .a51", """^(?:%|\.|#)?(?:include|incbin)\s+[\x22'](?<p>[^\x22']+)[\x22']""", true);
        Add(".f .for .f90 .f95 .f03 .f08", """^#?\s*include\s+[\x22'](?<p>[^\x22']+)[\x22']""", true);
        Add(".ass .ssa", """^(?:Audio File|Video File|Keyframes File|Timecodes File):\s*(?<p>.+)$""", true);
        Add(".avs .avsi", """\b(?:Import|AviSource|DirectShowSource|ImageSource|FFVideoSource|FFAudioSource|LWLibavVideoSource|AudioDub|WavSource|LoadPlugin)\s*\(\s*\x22(?<p>[^\x22]+)\x22""", true);
        Add(".vpy", """\b(?:Source|LWLibavSource|Read|ImageReader|LoadPlugin)\s*\(\s*(?:source\s*=\s*)?r?[\x22'](?<p>[^\x22']+)[\x22']""");
        Add(".ram .m4u .strm", """^(?<p>[^#;].+)$""");
        Add(".osu .osb", """^(?:(?:AudioFilename|BackgroundFilename)\s*:\s*|(?:0|1|Video|Background|Sample)\s*,\s*-?\d+\s*,\s*(?:\d+\s*,\s*)?|(?:Sprite|Animation)\s*,\s*\w+\s*,\s*\w+\s*,\s*)[\x22']?(?<p>[^,'\x22]+)""", true);
        Add(".sm .ssc .dwi", """^#(?:MUSIC|BANNER|BACKGROUND|CDTITLE|JACKET|CDIMAGE|LYRICSPATH|PREVIEW|FILE|BG|CDTITLE):(?<p>[^;]+);""", true);
        Add(".bms .bme .bml .pms", """^#(?:WAV[A-Z0-9]{2}|BMP[A-Z0-9]{2}|BANNER|STAGEFILE|BACKBMP|PREVIEW)\s+(?<p>.+)$""", true);
        Add(".csd .orc", """(?:^#include\s+|\b(?:diskin2?|soundin|mp3in|pvsfread)\s+)\x22(?<p>[^\x22]+)\x22""");
        Add(".rpp-bak .rtracktemplate", """^FILE\s+\x22(?<p>[^\x22]+)\x22""");
        Add(".xcconfig", """^#include\??\s*\x22(?<p>[^\x22]+)\x22""");
        Add(".xcfilelist", """^(?<p>[^#].*)$""");
        Add(".pbxproj", """\bisa\s*=\s*PBXFileReference\s*;[^{}]*\bpath\s*=\s*\x22?((?<p>[^\x22;]+))\x22?\s*;""");
        Add(".gyp .gypi", """[\x22'](?:includes|sources|inputs)[\x22']\s*:\s*\[\s*[\x22'](?<p>[^'\x22]+)[\x22']""");
        Add(".org", """\[\[file:(?<p>[^\]]+)\]""");
        Add(".typ", """#(?:image|read|csv|bibliography|json|yaml|xml|toml|include|import)\s*\(?\s*\x22(?<p>[^\x22]+)\x22""");
        Add(".lyx", """^filename\s+(?<p>.+)$""");
        Add(".bib .bibtex", """^\s*(?:file|local-url)\s*=\s*[\x22{](?<p>[^}\x22]+)[\x22}]""", true);
        Add(".ris", """^(?:L1|L2|L4)\s+-\s+(?<p>.+)$""");
        Add(".enw", """^%(?:>|U)\s+(?<p>.+)$""");
        Add(".textile", """!(?<p>[^!\s()]+)(?:\([^()]*\))?!""");
        Add(".pod", """^=for\s+html\s+<img\s+src=['\x22](?<p>[^'\x22]+)['\x22]""", true);
        Add(".dox", """(?:^@INCLUDE\s*=\s*|[@\\](?:image\s+\w+|include|dotfile|htmlinclude)\s+)[\x22']?(?<p>[^\s\x22']+)""");
        Add(".roff .man .groff .troff", """^\.(?:so|mso|PSPIC)\s+(?<p>\S+)""");
        Add("docker", """^COPY\s+[\x22']?(?<p>[^'\x22\s]+)[\x22']?\s+[^ ]+\s*$""", true);
        return rules;
    }

    internal static IEnumerable<string> Read(string ext,string text,CancellationToken token)
    {
        var regex = Rules[ext];
        using var input = new StringReader(text);
        bool inBlock = false;
        while (input.ReadLine() is string raw)
        {
            token.ThrowIfCancellationRequested();
            if (raw.Length > 65536) throw new InvalidDataException("Línea superior a 64 KiB en una referencia de texto.");
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (inBlock) { inBlock = !line.Contains("*/"); continue; }
            if (line.StartsWith("/*")) { inBlock = !line.Contains("*/"); continue; }
            if (line.StartsWith("//") || line.StartsWith(';') || line.StartsWith("--") || line.StartsWith("::")) continue;
            if (line.StartsWith('#') && ext is ".pl" or ".pm" or ".t" or ".jl" or ".tcl" or ".tk" or ".coffee" or ".litcoffee" or ".ex" or ".exs" or ".vpy" or ".avs" or ".avsi" or ".nim" or ".nims") continue;
            if (ext == ".iss" && line.Contains("Flags: external",StringComparison.OrdinalIgnoreCase)) continue;
            foreach (Match hit in regex.Matches(line))
            {
                string value = hit.Groups["p"].Value.Trim();
                if (value.Length == 0 || value.StartsWith('-') || value.Contains('%') || value.Contains('#') && ext is ".bat" or ".cmd" ||
                    value.Contains("..*") || value.Contains("::") || value.Contains(" + ") || value.Contains("@ScriptDir")) continue;
                yield return value;
            }
        }
    }
}
