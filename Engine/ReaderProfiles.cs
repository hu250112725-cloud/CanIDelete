using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CanIDelete;

// Only built-in text readers can be assigned. Profiles contain no commands, paths or expressions.
internal static class ReaderProfiles
{
    internal static readonly Dictionary<string,string> Options = new()
    {
        [".json"]="JSON / JSONC", [".xml"]="XML", [".html"]="HTML", [".md"]="Markdown",
        [".css"]="CSS", [".ini"]="INI", [".yaml"]="YAML", [".toml"]="TOML", [".txt"]="Rutas de texto",
        [".csv"]="CSV", [".tsv"]="TSV", [".js"]="JavaScript", [".py"]="Python", [".lua"]="Lua",
        [".rb"]="Ruby", [".h"]="C / C++", [".sh"]="Shell", [".tex"]="LaTeX", [".rst"]="reStructuredText"
    };
    static readonly Regex Valid = new(@"^\.[a-z0-9][a-z0-9_+-]{0,22}$",RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
    internal static bool Allowed(string ext) => Valid.IsMatch(ext) && !FormatCatalog.Extensions.Contains(ext,StringComparer.OrdinalIgnoreCase);
    internal static IEnumerable<string> Parse(string path,string profile)
    {
        if (!Options.ContainsKey(profile)) throw new InvalidDataException("El lector seleccionado no está disponible.");
        if (profile == ".js") return WebAssets.Read(path);
        if (SourceReaders.Supports(profile)) return SourceReaders.Read(path,profile);
        if (StructuredReaders.Supports(profile)) return StructuredReaders.Read(path,profile);
        return Readers.TextLinks(profile,Readers.LoadText(path)).Select(x => x.Decoded);
    }
    internal static Dictionary<string,string> Load(string file)
    {
        var result = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length > 65536 || Scanner.Probe(file) != true) return result;
            var data = JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(file));
            if (data != null)
                foreach (var (k,v) in data.Take(256))
                    if (Allowed(k) && v != null && Options.ContainsKey(v)) result[k] = v;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return result;
    }
    internal static void Save(string file,Dictionary<string,string> profiles)
    {
        string directory = Path.GetDirectoryName(file)!;
        Directory.CreateDirectory(directory);
        if (Scanner.Probe(directory) != true || Scanner.Probe(file) == null) throw new IOException("No se puede guardar en la carpeta de ajustes.");
        string temp = Path.Combine(directory,Guid.NewGuid().ToString("N") + ".tmp");
        bool created = false;
        try
        {
            using (var output = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                created = true;
                JsonSerializer.Serialize(output,profiles);
            }
            File.Move(temp,file,true);
            created = false;
        }
        finally { if (created) try { File.Delete(temp); } catch (IOException) { } }
    }
}
