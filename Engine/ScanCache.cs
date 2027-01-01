using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace CanIDelete;

// One bounded cache per window. Only raw references are reusable, never the existence of targets.
public sealed class ScanCache
{
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicInfo
    {
        public long Created, Accessed, Written, Changed;
        public uint Attributes;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass,
        out BasicInfo data, uint size);

    private readonly record struct Stamp(long Length, long Created, long Written, long Changed, string? Profile);
    private sealed record Cached(Stamp Stamp, string[] Links, int Cost);
    private readonly Dictionary<string, Cached> entries = new(StringComparer.Ordinal);
    const int MaxCharacters = 4_000_000, MaxFiles = 16000;
    int size;

    public void Clear()
    {
        entries.Clear();
        size = 0;
    }

    internal IEnumerable<string> Read(string path, Func<IEnumerable<string>> parse, Report report, CancellationToken token,string? profile = null)
    {
        using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!GetFileInformationByHandleEx(file, 0, out var info, (uint)Marshal.SizeOf<BasicInfo>()) || info.Changed == 0)
        {
            foreach (var link in parse()) yield return link;
            yield break;
        }
        var stamp = new Stamp(RandomAccess.GetLength(file), info.Created, info.Written, info.Changed,profile);
        if (entries.TryGetValue(path, out var old))
        {
            if (old.Stamp == stamp)
            {
                report.Reused++;
                foreach (var link in old.Links) yield return link;
                yield break;
            }
            size -= old.Cost;
            entries.Remove(path);
        }
        List<string>? links = [];
        int cost = path.Length + 80;
        foreach (var link in parse())
        {
            token.ThrowIfCancellationRequested();
            if (links != null)
            {
                cost += link.Length + 24;
                if (cost > 200_000) links = null;
                else links.Add(link);
            }
            yield return link;
        }
        if (links == null || token.IsCancellationRequested) yield break;
        if (size + cost > MaxCharacters || entries.Count >= MaxFiles) Clear();
        entries[path] = new(stamp, links.ToArray(), cost);
        size += cost;
    }
}
