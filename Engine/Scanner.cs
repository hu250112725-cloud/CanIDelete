using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Linq;

namespace CanIDelete;

public sealed partial record Entry(string Source, string Destination, string Detail)
{
    public bool AtRisk { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public bool CanLocate { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public string DisplayPath { get; init; } = Source;
    public string Title => Path.GetFileName(Source) is { Length: > 0 } n ? n : Source;
    public string Kind => Path.GetExtension(Source).TrimStart('.').ToUpperInvariant();
}
public sealed record Edge(string Source, string Destination, [property: System.Text.Json.Serialization.JsonIgnore] string Raw, bool? Exists)
{
    [System.Text.Json.Serialization.JsonIgnore] public string? GodotRoot { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public string? UnityScope { get; init; }
}
public sealed record Impact(string Source, string Destination, string After, bool AtRisk, string Detail);
public sealed partial class Report
{
    public int Parsed, Unsupported, Partial, Internal, Reused;
    [System.Text.Json.Serialization.JsonIgnore] public CandidateIndex Candidates { get; } = new();
    public Dictionary<string, int> OmittedFormats { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<Entry> Matches { get; } = [];
    public List<Entry> Broken { get; } = [];
    public List<Entry> Warnings { get; } = [];
    public List<Edge> Edges { get; } = [];
    public required string Target { get; init; }
    public required bool Folder { get; init; }
    public bool Contains(string path) => Folder ? Scanner.Inside(path, Target) : path.Equals(Target, StringComparison.OrdinalIgnoreCase);

    public List<Impact> SimulateRename(string newName)
    {
        string stem = newName.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (newName.Length is 0 or > 255 || newName.Trim() != newName || newName.EndsWith('.') ||
            newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && "123456789¹²³".Contains(stem[3])))
            throw new IOException("Indica un nombre válido de Windows, sin carpetas ni rutas.");
        if (!Folder && !Path.GetExtension(newName).Equals(Path.GetExtension(Target), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Conserva la extensión para simular el mismo tipo de archivo.");
        return SimulateCore(Path.GetDirectoryName(Target), newName);
    }

    public List<Impact> Simulate(string? newParent) => SimulateCore(newParent, null);
    List<Impact> SimulateCore(string? newParent, string? newName)
    {
        string? next = null;
        if (newParent != null)
        {
            var parent = Path.GetFullPath(newParent);
            if (Scanner.Probe(parent) != true || !Directory.Exists(parent)) throw new IOException("Selecciona una carpeta local disponible.");
            next = Path.Combine(parent, newName ?? Path.GetFileName(Target));
            if (newName != null && Contains(next)) throw new IOException("Prueba con un nombre distinto.");
            if (Contains(next)) throw new IOException("Elige otra carpeta, fuera del elemento que se movería.");
            if (Scanner.Probe(next) != false) throw new IOException("El nombre ya existe o no se puede verificar su disponibilidad.");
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
            string? resolved;
            if (edge.UnityScope is string scope)
            {
                string movedScope = Contains(scope) ? Move(scope) : scope;
                bool metaPair = edge.Destination.Equals(edge.Source + ".meta", StringComparison.OrdinalIgnoreCase);
                bool together = metaPair ? from == to : !to || Contains(edge.Destination + ".meta");
                resolved = together && Scanner.Inside(expected,movedScope) &&
                    Scanner.Inside(from ? Move(edge.Source) : edge.Source,movedScope) ? expected : null;
            }
            else if (!from) resolved = edge.Destination;
            else if (edge.GodotRoot is string project)
            {
                string movedRoot = Contains(project) ? Move(project) : project;
                resolved = Scanner.Inside(Move(edge.Source), movedRoot)
                    ? Scanner.GodotPath(movedRoot, edge.Raw) : null;
            }
            else resolved = Scanner.Resolve(Move(edge.Source), edge.Raw);
            bool risk = edge.Exists is null || !string.Equals(expected, resolved, StringComparison.OrdinalIgnoreCase);
            changes.Add(new(edge.Source, edge.Destination, expected, risk, risk ? (newName == null ? "Revisar ruta tras mover" : "Revisar ruta tras renombrar") : "Se conserva la ruta"));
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
        bool literal = ExtendedCatalog.Literal(source) || ExtraReaders.Supports(ext) || LibraryReaders.Supports(ext) || MediaReaders.Supports(ext) || SceneReaders.Supports(ext) || ext is ".lnk" or ".blend" or ".psd" or ".psb" or ".prproj";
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

    static string? GodotRoot(string item)
    {
        for (var folder = Path.GetDirectoryName(item); folder != null; folder = Path.GetDirectoryName(folder))
            if (Probe(Path.Combine(folder, "project.godot")) == true) return folder;
        return null;
    }

    internal static string GodotPath(string folder, string raw)
    {
        var tail = raw[6..];
        if (Path.IsPathRooted(tail) || tail.Contains(':')) throw new IOException("Ruta res:// inválida.");
        var full = Path.GetFullPath(tail, folder);
        if (!Inside(full, folder)) throw new IOException("Ruta fuera del proyecto Godot.");
        return full;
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
                if ((File.GetAttributes(here) & (FileAttributes.ReparsePoint | FileAttributes.Offline | (FileAttributes)0x440000)) != 0) return null;
            }
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }
    static bool Local(string path) => !path.StartsWith(@"\\") &&
        new DriveInfo(Path.GetPathRoot(path)!).DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Ram;

    public static Report Run(string target, string root, CancellationToken token, IProgress<string>? progress = null, ScanCache? session = null)
        => Run(target,root,token,progress,session,null);

    internal static Report Run(string target,string root,CancellationToken token,IProgress<string>? progress,
        ScanCache? session,IReadOnlyDictionary<string,string>? profiles)
    {
        token.ThrowIfCancellationRequested();
        target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (Probe(target) != true || Probe(root) != true) throw new IOException("Selecciona rutas locales disponibles, sin enlaces de sistema ni archivos solo en la nube.");
        if (Path.GetPathRoot(target) == target) throw new IOException("Selecciona un archivo o una carpeta dentro de la unidad.");
        bool folder = Directory.Exists(target);
        if (!Directory.Exists(root)) throw new IOException("No se encuentra la carpeta de búsqueda.");
        bool audit = folder && root.Equals(target, CI);
        if (folder && !audit && Inside(root, target)) throw new IOException("Selecciona la carpeta completa o una ubicación fuera de ella.");
        var result = new Report { Target = target, Folder = folder, IsAudit = audit, ScanRoot = root };
        var unity = new UnityIndex();
        var pending = new Stack<string>();
        pending.Push(root);
        // Include outgoing links to model moving either a document or an entire tree.
        if (!Inside(target, root) && folder) pending.Push(target);
        var cache = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);
        int count = 0;
        void Inspect(FileSystemInfo info)
        {
            string item = info.FullName;
            FormatCoverage? stats = null;
            try
            {
                if (++count % 200 == 0) progress?.Report($"{count:N0} elementos revisados");
                var attrs = info.Attributes;
                if ((attrs & (FileAttributes.ReparsePoint | FileAttributes.Offline | (FileAttributes)0x440000)) != 0)
                {
                    result.Warnings.Add(new(item, "", "Enlace de sistema o archivo no disponible localmente."));
                    return;
                }
                if (attrs.HasFlag(FileAttributes.Directory)) { pending.Push(item); return; }
                if (info is FileInfo file) result.TrackSize(file);
                result.Candidates.Add(item);
                string ext = ExtendedCatalog.Extension(item);
                string? family = ExtendedCatalog.Family(ext);
                string? profile = family == null ? profiles?.GetValueOrDefault(ext) : null;
                stats = result.Track(item, ext);
                bool media = MediaReaders.Supports(ext), scene = SceneReaders.Supports(ext);
                if (profile != null) stats.Profile = ReaderProfiles.Options[profile];
                bool partial = profile != null || family != null || ExtraReaders.Supports(ext) || media || scene || ext == ".pdf" || GeoReaders.Supports(ext) || StudioReaders.Supports(ext) || SourceReaders.Supports(ext) || WebAssets.Supports(ext) || StructuredReaders.Supports(ext)
                    || LibraryReaders.Supports(ext) || PublishingReaders.Supports(ext) || Readers.IsTemplate(ext)
                    || ext is ".blend" or ".psd" or ".psb" or ".prproj";
                if (!partial && ext != ".lnk" && !Readers.Supports(ext))
                {
                    string key = ext.Length > 0 ? ext : "(sin extensión)";
                    result.OmittedFormats[key] = result.OmittedFormats.GetValueOrDefault(key) + 1;
                    stats.Skipped++;
                    result.Unsupported++;
                    return;
                }
                IEnumerable<string> Parse() => ext switch
                {
                    _ when profile != null => ReaderProfiles.Parse(item,profile),
                    _ when family != null => ExpandedReaders.Read(item,ext,family,token),
                    ".lnk" => new[] { Shortcut.Read(item) },
                    ".prproj" => Premiere.Read(item),
                    ".blend" => Blender.Read(item, token),
                    ".psd" or ".psb" => Photoshop.Read(item),
                    _ when ExtraReaders.Supports(ext) => ExtraReaders.Read(item),
                    _ when media => MediaReaders.Read(item),
                    _ when scene => SceneReaders.Read(item),
                    _ when WebAssets.Supports(ext) => WebAssets.Read(item),
                    _ when LibraryReaders.Supports(ext) => LibraryReaders.Read(item),
                    _ when PublishingReaders.Supports(ext) => PublishingReaders.Read(item),
                    ".pdf" => PdfLinks.Read(item, token),
                    _ when GeoReaders.Supports(ext) => GeoReaders.Read(item),
                    _ when StudioReaders.Supports(ext) => StudioReaders.Read(item),
                    _ when SourceReaders.Supports(ext) => SourceReaders.Read(item),
                    _ when StructuredReaders.Supports(ext) => StructuredReaders.Read(item),
                    _ => Readers.Read(item)
                };
                var refs = session == null ? Parse() : session.Read(item, Parse, result, token,profile);
                if (family == "unity")
                {
                    unity.Add(item,root,refs,token);
                    refs = Array.Empty<string>();
                }
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var forms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string? project = null;
                bool warned = false;
                foreach (var raw in refs)
                {
                    token.ThrowIfCancellationRequested();
                    string? dest;
                    bool resource = ext is ".gd" or ".tscn" or ".tres" or ".godot" or ".gdshader" or ".gdshaderinc" or ".import" && raw.StartsWith("res://", CI);
                    try
                    {
                        if (resource && project == null)
                        {
                            if (warned) continue;
                            project = GodotRoot(item);
                            if (project == null)
                            {
                                result.Warnings.Add(new(item, "", "No se encontró project.godot para resolver res://."));
                                warned = true;
                                continue;
                            }
                        }
                        dest = resource ? GodotPath(project!, raw) : Resolve(item, raw);
                    }
                    catch (Exception ex) when (ex is ArgumentException or UriFormatException or IOException or NotSupportedException)
                    { result.Warnings.Add(new(item, "", "Referencia no interpretable.")); continue; }
                    if (dest == null) continue;
                    bool abs = Path.IsPathRooted(raw) || raw.StartsWith("file:", CI) || ext == ".lnk";
                    if (!forms.Add(resource ? "res:" + dest : (abs ? "abs:" : "rel:") + dest)) continue;
                    if (!cache.TryGetValue(dest, out var exists)) cache[dest] = exists = Probe(dest);
                    result.Edges.Add(new(item, dest, raw, exists) { GodotRoot = resource ? project : null });
                    if (!seen.Add(dest)) continue;
                    if (exists == null) result.Warnings.Add(new(item, dest, "No se pudo comprobar el destino."));
                    if (exists == false) result.Broken.Add(new(item, dest, "Destino no encontrado"));
                    else if (result.Contains(dest) && !result.Contains(item))
                        result.Matches.Add(new(item, dest, folder ? Path.GetRelativePath(target, dest) : Path.GetFileName(dest)));
                }
                if (partial) { stats.Partial++; result.Partial++; }
                else stats.Read++;
                if (result.Contains(item)) result.Internal++;
                result.Parsed++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { if (stats != null) stats.Failed++; result.Warnings.Add(new(item, "", ex is EndOfStreamException ? "El archivo está incompleto o truncado." : ex.Message)); }
        }
        if (!folder && !Inside(target, root)) Inspect(new FileInfo(target));
        while (pending.TryPop(out var dir))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                foreach (var item in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    Inspect(item);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { result.Warnings.Add(new(dir, "", ex.Message)); }
        }
        unity.Resolve(result,token);
        result.Finish(token);
        return result;
    }

}
