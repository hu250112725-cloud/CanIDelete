using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace CanIDelete;

public sealed class FormatCoverage
{
    public required string Extension { get; init; }
    public int Read { get; internal set; }
    public int Partial { get; internal set; }
    public int Skipped { get; internal set; }
    public int Failed { get; internal set; }
    internal string? Profile { get; set; }
    public string Detail => Profile != null ? "Lector personalizado · " + Profile : Extension switch
    {
        _ when ExtendedCatalog.Family(Extension) != null => ExtendedCatalog.Title(Extension),
        ".glb" or ".gltf" => "Imágenes y búferes externos",
        ".obj" or ".mtl" => "Materiales y mapas de texturas",
        ".tscn" or ".tres" or ".gd" => "Recursos de Godot y cargas literales",
        ".blend" => "Recursos externos de Blender",
        ".psd" or ".psb" => "Objetos vinculados en Photoshop",
        ".prproj" => "Rutas de medios en Premiere",
        ".html" or ".htm" => "src, href, carteles de vídeo y objetos",
        ".tsx" => "Módulos de TypeScript o imágenes de Tiled XML",
        ".svg" => "Atributos href y url()",
        ".css" => "url() y reglas @import",
        ".md" or ".markdown" => "Enlaces y definiciones de Markdown",
        ".lnk" or ".url" => "Destinos locales de accesos directos",
        ".webmanifest" => "Iconos, capturas y accesos directos",
        _ when WebAssets.Supports(Extension) => "Importaciones y rutas literales con extensión",
        _ when Extension == ".pdf" || StudioReaders.Supports(Extension) || SourceReaders.Supports(Extension) || ExtraReaders.Supports(Extension)
            || GeoReaders.Supports(Extension) => FormatCatalog.Category(Extension),
        _ when StructuredReaders.Supports(Extension) || LibraryReaders.Supports(Extension) ||
            PublishingReaders.Supports(Extension) || Readers.IsTemplate(Extension) => FormatCatalog.Category(Extension),
        _ when MediaReaders.Supports(Extension) => "Rutas locales de medios",
        _ when Readers.Supports(Extension) => "Enlaces externos del documento",
        _ => "Solo se reconoce como destino"
    };
    public int Total => Read + Partial + Skipped + Failed;
    public string Status => string.Join("   ·   ", new[] {
        Read == 0 ? null : Read == 1 ? "1 leído" : $"{Read:N0} leídos",
        Partial == 0 ? null : Partial == 1 ? "1 parcial" : $"{Partial:N0} parciales",
        Skipped == 0 ? null : $"{Skipped:N0} sin lector",
        Failed == 0 ? null : $"{Failed:N0} sin completar"
    }.Where(s => s != null));
}

public sealed record Dependency(string Source, string Via, int Depth);

public sealed partial class Report
{
    public bool IsAudit { get; init; }
    public int Unlinked { get; private set; }
    public Dictionary<string, FormatCoverage> Coverage { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int SourceCount { get; private set; }
    public int Failed { get; private set; }
    public List<Dependency> Indirect { get; } = [];
    public List<Entry> Outgoing { get; } = [];
    public List<Entry> Contents { get; } = [];
    readonly List<string> files = [];

    internal FormatCoverage Track(string file, string extension)
    {
        if (Folder && Contains(file)) files.Add(file);
        var key = extension.Length == 0 ? "(sin extensión)" : extension;
        if (!Coverage.TryGetValue(key, out var stats))
            Coverage[key] = stats = new() { Extension = key };
        return stats;
    }

    internal void Finish(CancellationToken token)
    {
        SourceCount = Matches.Select(m => m.Source).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        Failed = Coverage.Values.Sum(s => s.Failed);
        var incoming = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var inside = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var parents = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var sent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in Edges)
        {
            token.ThrowIfCancellationRequested();
            // Preserve both forms for move simulation, count a document/destination pair only once here.
            if (!sent.Add(e.Source + "\0" + e.Destination)) continue;
            var from = Contains(e.Source);
            if (e.Exists == true && Inventory.ContainsKey(e.Destination) && !e.Source.Equals(e.Destination, StringComparison.OrdinalIgnoreCase))
            {
                if (!Users.TryGetValue(e.Destination, out var users)) Users[e.Destination] = users = [];
                users.Add(e.Source);
            }
            if (SourceCount > 0 && !from && e.Exists == true && !Contains(e.Destination))
            {
                if (!parents.TryGetValue(e.Destination, out var sources)) parents[e.Destination] = sources = [];
                sources.Add(e.Source);
            }
            if (Contains(e.Destination))
            {
                if (Folder)
                {
                    var map = from ? inside : incoming;
                    map[e.Destination] = map.GetValueOrDefault(e.Destination) + 1;
                }
            }
            else if (from)
                Outgoing.Add(new(e.Source, e.Destination, e.Exists switch {
                    false => "Falta", null => "Sin verificar", true => "Enlace local" }) { AtRisk = e.Exists != true });
        }
        foreach (var file in files.OrderByDescending(f => incoming.GetValueOrDefault(f))
                                  .ThenByDescending(f => inside.GetValueOrDefault(f))
                                  .ThenBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            int external = incoming.GetValueOrDefault(file), local = inside.GetValueOrDefault(file);
            if (local + external == 0) Unlinked++;
            string detail = !IsAudit ? $"{external:N0} desde fuera   ·   {local:N0} internos" :
                local switch { 0 => "Sin referencias internas", 1 => "1 referencia interna", _ => $"{local:N0} referencias internas" };
            Contents.Add(new(file, "", detail) { AtRisk = external > 0, Uses = local + external });
        }
        files.Clear();
        Summarize();
        // Breadth-first from all direct users. A cycle or multiple routes must not duplicate a file.
        var queue = new Queue<(string File, int Depth)>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var match in Matches)
            if (visited.Add(match.Source)) queue.Enqueue((match.Source, 1));
        while (queue.TryDequeue(out var node))
        {
            token.ThrowIfCancellationRequested();
            if (!parents.TryGetValue(node.File, out var sources)) continue;
            foreach (string source in sources)
            {
                if (!visited.Add(source)) continue;
                Indirect.Add(new(source, node.File, node.Depth + 1));
                queue.Enqueue((source, node.Depth + 1));
            }
        }
    }
}
