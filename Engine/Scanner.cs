using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Linq;

namespace CanIDelete;

public sealed record Entry(string Source, string Destination, string Detail)
{
    public bool AtRisk { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public string DisplayPath { get; init; } = Source;
    public string Title => Path.GetFileName(Source) is { Length: > 0 } n ? n : Source;
    public string Kind => Path.GetExtension(Source).TrimStart('.').ToUpperInvariant();
}
public sealed record Edge(string Source, string Destination, [property: System.Text.Json.Serialization.JsonIgnore] string Raw, bool? Exists);
public sealed record Impact(string Source, string Destination, string After, bool AtRisk, string Detail);
public sealed class Report
{
    public int Parsed, Unsupported, Partial, Internal;
    public Dictionary<string, int> OmittedFormats { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<Entry> Matches { get; } = [];
    public List<Entry> Broken { get; } = [];
    public List<Entry> Warnings { get; } = [];
    public List<Edge> Edges { get; } = [];
    public required string Target { get; init; }
    public required bool Folder { get; init; }
    public bool Contains(string path) => Folder ? Scanner.Inside(path, Target) : path.Equals(Target, StringComparison.OrdinalIgnoreCase);

    public List<Impact> Simulate(string? newParent)
    {
        string? next = null;
        if (newParent != null)
        {
            var parent = Path.GetFullPath(newParent);
            if (Scanner.Probe(parent) != true || !Directory.Exists(parent)) throw new IOException("Selecciona una carpeta local disponible.");
            next = Path.Combine(parent, Path.GetFileName(Target));
            if (Contains(next)) throw new IOException("Elige otra carpeta, fuera del elemento que se movería.");
            if (Scanner.Probe(next) != false) throw new IOException("El nombre ya existe en ese destino. Elige otra carpeta.");
        }
        string Move(string path) => path.Equals(Target, StringComparison.OrdinalIgnoreCase)
            ? next! : Path.Combine(next!, Path.GetRelativePath(Target, path));
        List<Impact> changes = [];
        foreach (var edge in Edges)
        {
            bool from = Contains(edge.Source), to = Contains(edge.Destination);
            if ((!from && !to) || edge.Exists == false) continue;
            if (next == null)
            {
                if (!from) changes.Add(new(edge.Source, edge.Destination, "", true, "Se perdería el destino"));
                continue;
            }
            string expected = to ? Move(edge.Destination) : edge.Destination;
            string? resolved = from ? Scanner.Resolve(Move(edge.Source), edge.Raw) : edge.Destination;
            bool risk = edge.Exists is null || !string.Equals(expected, resolved, StringComparison.OrdinalIgnoreCase);
            changes.Add(new(edge.Source, edge.Destination, expected, risk, risk ? "Revisar ruta tras mover" : "Se conserva la ruta"));
        }
        // A pair can have both a relative link and an absolute one. Show the worst outcome per pair.
        return changes.OrderByDescending(i => i.AtRisk).DistinctBy(i => i.Source + "\0" + i.Destination, StringComparer.OrdinalIgnoreCase).ToList();
    }
}

public static class Scanner
{
    const StringComparison CI = StringComparison.OrdinalIgnoreCase;
    internal static bool Inside(string path, string folder) =>
        path.Equals(folder, CI) || path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + "\\", CI);

    public static string? Resolve(string source, string raw)
    {
        var s = raw.Trim();
        string ext = Path.GetExtension(source).ToLowerInvariant();
        if (s.Length == 0 || s.StartsWith("//") || s.StartsWith(@"\\") || s.StartsWith('#')) return null;
        bool literal = ext is ".lnk" or ".blend" or ".psd" or ".psb" or ".prproj";
        if (s.StartsWith("file:", CI))
        {
            // Adobe XMP also stores foreign volume names as file://Macintosh%20HD/...
            if (s.StartsWith("file://", CI) && !s.StartsWith("file:///", CI) &&
                !(s.Length > 9 && char.IsAsciiLetter(s[7]) && s[8] == ':')) return null;
            var uri = new Uri(s);
            if (uri.IsUnc || uri.Host.Length != 0) return null;
            s = uri.LocalPath;
        }
        else if (!literal)
        {
            int stop = s.IndexOfAny(['?', '#']);
            if (stop >= 0) s = s[..stop];
            if (s.Length == 0 || s.StartsWith('/')) return null;
            s = Uri.UnescapeDataString(s);
        }
        if (s.Length == 0 || s.StartsWith(@"\\") || s.StartsWith("//") || s.StartsWith('/') || (s.Length > 2 && s.IndexOf(':', 2) >= 0) ||
            (s.Contains(':') && !(s.Length > 2 && char.IsAsciiLetter(s[0]) && s[1] == ':' && Path.IsPathFullyQualified(s)))) return null;
        string full = Path.GetFullPath(s, Path.GetDirectoryName(source)!);
        return Path.TrimEndingDirectorySeparator(full);
    }

    // Only probe real local paths. Access errors and reparse points must not count as missing.
    internal static bool? Probe(string path)
    {
        try
        {
            if (!Local(path)) return null;
            var root = Path.GetPathRoot(path)!;
            string here = root;
            foreach (var part in path[root.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
            {
                here = Path.Combine(here, part);
                if ((File.GetAttributes(here) & (FileAttributes.Offline | FileAttributes.ReparsePoint)) != 0) return null;
            }
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }
    static bool Local(string path) => !path.StartsWith(@"\\") &&
        new DriveInfo(Path.GetPathRoot(path)!).DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram;

    public static Report Run(string target, string root, CancellationToken token, IProgress<string>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (Probe(target) != true || Probe(root) != true) throw new IOException("Selecciona rutas locales disponibles, sin enlaces de sistema ni archivos solo en la nube.");
        if (Path.GetPathRoot(target) == target) throw new IOException("Selecciona un archivo o una carpeta dentro de la unidad.");
        bool folder = Directory.Exists(target);
        if (!Directory.Exists(root)) throw new IOException("No se encuentra la carpeta de búsqueda.");
        if (folder && Inside(root, target)) throw new IOException("Elige una carpeta de búsqueda fuera de la carpeta que quieres eliminar.");
        var result = new Report { Target = target, Folder = folder };
        var pending = new Stack<string>();
        pending.Push(root);
        // Include outgoing links to model moving either a document or an entire tree.
        if (!Inside(target, root) && folder) pending.Push(target);
        var cache = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);
        int count = 0;
        void Inspect(string item)
        {
            try
            {
                if (++count % 200 == 0) progress?.Report($"{count:N0} elementos revisados");
                var attrs = File.GetAttributes(item);
                if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                {
                    result.Warnings.Add(new(item, "", "Enlace de sistema o archivo no disponible localmente."));
                    return;
                }
                if (attrs.HasFlag(FileAttributes.Directory)) { pending.Push(item); return; }
                string ext = Path.GetExtension(item).ToLowerInvariant();
                bool creative = ext is ".blend" or ".psd" or ".psb" or ".prproj";
                if (!creative && ext != ".lnk" && !Readers.Supports(ext))
                {
                    string key = ext.Length > 0 ? ext : "(sin extensión)";
                    result.OmittedFormats[key] = result.OmittedFormats.GetValueOrDefault(key) + 1;
                    result.Unsupported++;
                    return;
                }
                IEnumerable<string> refs = ext switch
                {
                    ".lnk" => new[] { Shortcut.Read(item) },
                    ".prproj" => Premiere.Read(item),
                    ".blend" => Blender.Read(item, token),
                    ".psd" or ".psb" => Photoshop.Read(item),
                    _ => Readers.Read(item)
                };
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var forms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var raw in refs)
                {
                    token.ThrowIfCancellationRequested();
                    string? dest;
                    try { dest = Resolve(item, raw); }
                    catch (Exception ex) when (ex is ArgumentException or UriFormatException or IOException or NotSupportedException)
                    { result.Warnings.Add(new(item, "", "Referencia no interpretable.")); continue; }
                    if (dest == null) continue;
                    bool abs = Path.IsPathRooted(raw) || raw.StartsWith("file:", CI) || ext == ".lnk";
                    if (!forms.Add((abs ? "abs:" : "rel:") + dest)) continue;
                    if (!cache.TryGetValue(dest, out var exists)) cache[dest] = exists = Probe(dest);
                    result.Edges.Add(new(item, dest, raw, exists));
                    if (!seen.Add(dest)) continue;
                    if (exists == null) result.Warnings.Add(new(item, dest, "No se pudo comprobar el destino."));
                    if (exists == false) result.Broken.Add(new(item, dest, "Destino no encontrado"));
                    else if (result.Contains(dest) && !result.Contains(item))
                        result.Matches.Add(new(item, dest, folder ? Path.GetRelativePath(target, dest) : Path.GetFileName(dest)));
                }
                if (creative) result.Partial++;
                if (result.Contains(item)) result.Internal++;
                result.Parsed++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { result.Warnings.Add(new(item, "", ex is EndOfStreamException ? "El archivo está incompleto o truncado." : ex.Message)); }
        }
        if (!folder && !Inside(target, root)) Inspect(target);
        while (pending.TryPop(out var dir))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                foreach (var item in Directory.EnumerateFileSystemEntries(dir))
                {
                    token.ThrowIfCancellationRequested();
                    Inspect(item);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { result.Warnings.Add(new(dir, "", ex.Message)); }
        }
        return result;
    }

}
