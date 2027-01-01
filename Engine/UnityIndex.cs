using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace CanIDelete;

// GUIDs are cached as tokens, never as resolved paths. Rebuild the index at every scan.
internal sealed class UnityIndex
{
    private const string Owner = "meta:";
    private const string Ref = "guid:";
    private static readonly Regex GuidKey = new(@"(?:^|[{, \t])guid:[ \t]*([a-fA-F0-9]{32})(?:[}, \t]|$)",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,TimeSpan.FromMilliseconds(200));
    private readonly Dictionary<string,string?> ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Source,string Key)> pending = [];
    private readonly HashSet<string> unique = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,string> roots = new(StringComparer.OrdinalIgnoreCase);

    internal static IEnumerable<string> Parse(string input, bool metadata)
    {
        using var reader = new StringReader(input);
        bool header = false, declared = false;
        int count = 0;
        while (reader.ReadLine() is string line)
        {
            if (line.Length == 0) continue;
            if (line.Length > 1024 * 1024) throw new InvalidDataException("Línea de Unity demasiado larga.");
            if (!header)
            {
                if (metadata ? !line.StartsWith("fileFormatVersion:") : !line.StartsWith("%YAML"))
                    throw new InvalidDataException("Se requiere un archivo de Unity serializado en texto.");
                header = true;
            }
            if (!line.Contains("guid:",StringComparison.Ordinal)) continue;
            int comment = line.IndexOf('#');
            if (comment >= 0) line = line[..comment];
            bool own = metadata && line.StartsWith("guid:",StringComparison.Ordinal);
            if (!own && !line.Contains("fileID:",StringComparison.Ordinal) && !line.TrimStart().StartsWith("guid:",StringComparison.Ordinal)) continue;
            foreach (Match m in GuidKey.Matches(line))
            {
                if (++count > 50000) throw new InvalidDataException("Demasiadas referencias de Unity.");
                string guid = m.Groups[1].Value;
                if (own)
                {
                    if (declared) throw new InvalidDataException("Identificador .meta duplicado.");
                    declared = true;
                    yield return Owner + guid;
                }
                else if (!guid.StartsWith("0000000000000000",StringComparison.Ordinal))
                    yield return Ref + guid;
            }
        }
        if (!header || metadata && !declared) throw new InvalidDataException("Falta la cabecera o identidad de Unity.");
    }

    private string Scope(string source, string root)
    {
        var folder = Path.GetDirectoryName(source)!;
        if (roots.TryGetValue(folder,out string? scope)) return scope;
        for (string? dir = folder; dir != null && Scanner.Inside(dir,root); dir = Path.GetDirectoryName(dir))
        {
            var name = Path.GetFileName(dir);
            if (name.Equals("Assets",StringComparison.OrdinalIgnoreCase) || name.Equals("Packages",StringComparison.OrdinalIgnoreCase))
                return roots[folder] = Path.GetDirectoryName(dir) ?? root;
        }
        return roots[folder] = root;
    }

    public void Add(string source, string root, IEnumerable<string> tokens,CancellationToken token)
    {
        string scope = Scope(source, root);
        var refs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? owner = null;
        foreach (string item in tokens)
        {
            token.ThrowIfCancellationRequested();
            if (item.StartsWith(Owner,StringComparison.Ordinal)) owner = item[Owner.Length..];
            else refs.Add(item[Ref.Length..]);
        }
        if (owner != null)
        {
            string key = scope + "\0" + owner;
            if (!ids.TryAdd(key,source[..^5])) ids[key] = null;
        }
        foreach (var id in refs) pending.Add((source,scope + "\0" + id));
    }

    public void Resolve(Report result,CancellationToken token)
    {
        foreach (var (key,resource) in ids)
        {
            token.ThrowIfCancellationRequested();
            if (resource == null) continue;
            string meta = resource + ".meta";
            result.Companions[resource] = meta;
            if (result.Inventory.ContainsKey(resource))
            {
                result.Edges.Add(new(resource,meta,Path.GetFileName(meta),true) { UnityScope = Scope(meta,result.ScanRoot) });
                if (!result.Contains(resource) && result.Contains(meta)) result.Matches.Add(new(resource,meta,"Metadatos de Unity"));
            }
        }
        var availability = new Dictionary<string,bool?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (source,key) in pending)
        {
            token.ThrowIfCancellationRequested();
            if (!ids.TryGetValue(key,out string? dest) || dest == null)
            {
                if (unique.Add(source)) result.Warnings.Add(new(source,"","Uno o más GUID de Unity no se pudieron asociar a un .meta único en el proyecto."));
                continue;
            }
            if (source.Equals(dest,StringComparison.OrdinalIgnoreCase)) continue;
            if (!availability.TryGetValue(dest,out var exists)) availability[dest] = exists = Scanner.Probe(dest);
            result.Edges.Add(new(source,dest,"guid:" + key[^32..],exists) { UnityScope = Scope(source,result.ScanRoot) });
            if (exists == null) result.Warnings.Add(new(source,dest,"No se pudo verificar el recurso de Unity."));
            else if (!exists.Value) result.Broken.Add(new(source,dest,"Falta el archivo asociado al .meta de Unity"));
            else if (result.Contains(dest) && !result.Contains(source)) result.Matches.Add(new(source,dest,"Unity · " + Path.GetFileName(dest)));
        }
    }
}

public sealed partial class Report
{
    internal Dictionary<string,string> Companions { get; } = new(StringComparer.OrdinalIgnoreCase);
}
