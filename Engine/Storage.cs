using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading;

namespace CanIDelete;

public sealed record LocalFile(string Path, long Length, long WrittenTicks, string Category)
{
    public string Size => Storage.Size(Length);
    public (string Path, long Length, long WrittenTicks) Stamp => (Path, Length, WrittenTicks);
}

public static class Storage
{
    public static string Size(long bytes)
    {
        if (bytes < 1024) return $"{bytes:N0} B";
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];
        double n = bytes;
        int i = 0;
        while (n >= 1024 && i < units.Length-1) { n /= 1024; i++; }
        return $"{n:0.#} {units[i]}";
    }
    public static string Category(string ext) => ext.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" or ".webp" or ".png" or ".svg" or ".gif" or ".bmp" or ".tiff" or ".tif" or ".heic" or ".avif" or ".ico" or ".psd" or ".psb" or ".kra" or ".raw" or ".dng" => "Imágenes",
        ".mp4" or ".mov" or ".webm" or ".avi" or ".mkv" or ".mp3" or ".wav" or ".flac" or ".aac" or ".ogg" or ".m4a" or ".wmv" or ".m4v" => "Audio y vídeo",
        ".pdf" or ".txt" or ".md" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".csv" or ".pptx" or ".rtf" or ".odt" or ".epub" => "Documentos",
        ".msi" or ".msix" or ".msixbundle" or ".appx" or ".apk" => "Instaladores",
        ".zip" or ".7z" or ".rar" or ".gz" or ".tar" or ".iso" or ".bz2" => "Comprimidos",
        ".tmp" or ".temp" or ".part" or ".crdownload" or ".bak" or ".old" or ".swp" => "Temporales y copias",
        ".js" or ".ts" or ".json" or ".rs" or ".go" or ".html" or ".css" or ".vue" or ".py" or ".cs" or ".cpp" or ".xml" or ".php" or ".h" or ".java" or ".jsx" or ".tsx" => "Código",
        _ when ExtraReaders.Supports(ext) || SourceReaders.Supports(ext.ToLowerInvariant()) => "Código",
        _ => ExtendedCatalog.Family(ext) switch
        {
            "office" or "odf" or "ole" or "flat" or "tex" or "doc" or "md" or "notes" => "Documentos",
            "model" or "scene" or "art" or "unity" => "Diseño y 3D",
            "media" or "sound" or "play" or "rhythm" => "Audio y vídeo",
            "code" or "script" or "include" or "build" or "js" or "css" or "html" or "xml" or "workspace" or "named" => "Código",
            _ => "Otros"
        }
    };
}
public sealed record SizeSlice(string Category, int Count, long Bytes);
public sealed record CopyInfo(string Path, int Uses, bool Review);
public sealed record CopyGroup(int Number, long Length, CopyInfo[] Copies)
{
    public long ReviewBytes => Length * Copies.Count(c => c.Review);
}
public sealed record DuplicateResult(List<CopyGroup> Groups, List<string> Skipped)
{
    public long ReviewBytes => Groups.Sum(g => g.ReviewBytes);
    public int ExtraCopies => Groups.Sum(g => g.Copies.Count(c => c.Review));
}
public sealed record FileChange(string Path, string Status, long Length, long Before);
public sealed record Changes(List<FileChange> Files, int NewBroken, int GoneBroken);

public sealed partial class Report
{
    [JsonIgnore] public string ScanRoot { get; init; } = "";
    [JsonIgnore] public Dictionary<string,LocalFile> Inventory { get; } = new(StringComparer.OrdinalIgnoreCase);
    [JsonIgnore] public Dictionary<string,List<string>> Users { get; } = new(StringComparer.OrdinalIgnoreCase);
    public long TotalBytes { get; private set; }
    public long UnusedBytes { get; private set; }
    public int WithoutUsers { get; private set; }
    public SizeSlice[] Sizes { get; private set; } = [];
    public int UseCount(string path) => Users.TryGetValue(path,out var sources) ? sources.Count : 0;
    public DuplicateResult? Duplicates { get; internal set; }
    public Changes? Delta { get; internal set; }

    internal void TrackSize(FileInfo info)
    {
        if (!Scanner.Inside(info.FullName, ScanRoot)) return;
        string path = info.FullName;
        if (!Inventory.TryAdd(path, new(path,info.Length,info.LastWriteTimeUtc.Ticks,Storage.Category(info.Extension))))
            Warnings.Add(new(path, "", "Hay nombres que solo difieren en mayúsculas. Revisa esta carpeta."));
    }

    internal void Summarize()
    {
        foreach (var file in Inventory.Values)
        {
            TotalBytes += file.Length;
            if (UseCount(file.Path) != 0) continue;
            WithoutUsers++;
            UnusedBytes += file.Length;
        }
        Sizes = Inventory.Values.GroupBy(f => f.Category)
            .Select(g => new SizeSlice(g.Key,g.Count(),g.Sum(f => f.Length)))
            .OrderByDescending(g => g.Bytes).ToArray();
    }

    public DuplicateResult VerifyCopies(CancellationToken token, IProgress<string>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        List<string> skipped = [];
        var verified = DuplicateVerifier.Find(Inventory.Values.Select(f => f.Stamp),skipped,token,progress);
        List<CopyGroup> groups = [];
        foreach (var paths in verified.OrderByDescending(g => Inventory[g[0]].Length)
                                      .ThenBy(g => g[0],StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            // Preserve every referenced path and always leave at least one physical copy.
            var copies = paths.OrderByDescending(UseCount).ThenBy(p => p.Length).ThenBy(p => p,StringComparer.OrdinalIgnoreCase)
                .Select((p,i) => new CopyInfo(p,UseCount(p),i > 0 && UseCount(p) == 0)).ToArray();
            groups.Add(new(groups.Count + 1,Inventory[paths[0]].Length,copies));
        }
        return new(groups, skipped);
    }

    public Changes Compare(Report previous, CancellationToken token)
    {
        if (!ScanRoot.Equals(previous.ScanRoot,StringComparison.OrdinalIgnoreCase) ||
            !Target.Equals(previous.Target,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Se necesitan dos análisis de la misma selección y ubicación.");
        List<FileChange> list = [];
        foreach (var (path, now) in Inventory)
        {
            token.ThrowIfCancellationRequested();
            if (!previous.Inventory.TryGetValue(path, out var before)) list.Add(new(path,"Nuevo",now.Length,0));
            else if (now.Length != before.Length || now.WrittenTicks != before.WrittenTicks)
                list.Add(new(path,"Modificado",now.Length,before.Length));
        }
        foreach (var (path,old) in previous.Inventory)
        {
            token.ThrowIfCancellationRequested();
            if (!Inventory.ContainsKey(path)) list.Add(new(path,"Ya no visible",0,old.Length));
        }
        static HashSet<string> Pairs(Report r) => r.Broken.Select(e => e.Source+"\0"+e.Destination).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var prior = Pairs(previous);
        var after = Pairs(this);
        return new(list,after.Count(k => !prior.Contains(k)),prior.Count(k => !after.Contains(k)));
    }
}
