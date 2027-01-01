using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace CanIDelete;

public sealed record PackItem(LocalFile File, string Relative, bool Selected)
{
    public bool Include { get; set; } = true;
    public string Reason => Selected ? "Selección" : "Recurso";
    public string Size => File.Size;
}

public sealed record PackPlan(string Root, List<PackItem> Items, int Missing, int Outside, int ExcludedCount, int Absolute)
{
    internal static bool Excluded(string path)
    {
        var n = Path.GetFileName(path).ToLowerInvariant();
        if (n.StartsWith(".env") || n.StartsWith("id_rsa") || n.StartsWith("id_ed25519") ||
            n is "credentials" or "credentials.json" or "secrets.json" or "desktop.ini" or "thumbs.db" or
            ".npmrc" or ".pypirc" or ".netrc" or ".git-credentials" or ".htpasswd" or "id_ecdsa" or "id_dsa" ||
            Path.GetExtension(n) is ".pem" or ".pfx" or ".p12" or ".key" or ".kdbx" or ".jks" or ".keystore")
            return true;
        if (path.Split('\\','/').Any(p => p.Equals(".ssh", StringComparison.OrdinalIgnoreCase) ||
            p.Equals(".aws", StringComparison.OrdinalIgnoreCase) || p.Equals(".git", StringComparison.OrdinalIgnoreCase))) return true;
        try { return (File.GetAttributes(path) & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.Encrypted)) != 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }

    public static PackPlan Build(Report r, IEnumerable<string> paths, CancellationToken token = default)
    {
        var ci = StringComparer.OrdinalIgnoreCase;
        var selected = paths.ToHashSet(ci);
        var queue = new Queue<string>(selected);
        var seen = new HashSet<string>(ci);
        var edges = r.Edges.ToLookup(e => e.Source,ci);
        List<PackItem> items = [];
        int missing = 0, outside = 0, blocked = 0, absolute = 0;
        while (queue.TryDequeue(out var path))
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(path)) continue;
            if (!r.Inventory.TryGetValue(path, out var file)) { outside++; continue; }
            if (Scanner.Probe(file.Path) != true || Excluded(file.Path)) { blocked++; continue; }
            items.Add(new(file, Path.GetRelativePath(r.ScanRoot, file.Path), selected.Contains(path)));
            if (r.Companions.TryGetValue(path,out var metadata)) queue.Enqueue(metadata);
            foreach (var edge in edges[path])
            {
                token.ThrowIfCancellationRequested();
                if (edge.Exists != true) { missing++; continue; }
                if (Path.IsPathRooted(edge.Raw) || edge.Raw.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) absolute++;
                if (edge.GodotRoot != null) queue.Enqueue(Path.Combine(edge.GodotRoot, "project.godot"));
                queue.Enqueue(edge.Destination);
            }
        }
        return new(r.ScanRoot,items.OrderByDescending(i => i.Selected).ThenBy(i => i.Relative,ci).ToList(),missing,outside,blocked,absolute);
    }

    public void Save(string destination, CancellationToken token = default, IProgress<string>? progress = null) =>
        PackWriter.Save(Root,Items.Where(i => i.Include).Select(i => i.File.Stamp).ToArray(),destination,token,progress);
}
