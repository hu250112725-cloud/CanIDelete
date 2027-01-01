using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using F = (string Path, long Length, long WrittenTicks);

namespace CanIDelete;

internal static class DuplicateVerifier
{
    private const int BufSize = 256 * 1024;
    private const FileAttributes Bad = FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Directory
        | (FileAttributes)0x40000 | (FileAttributes)0x400000; // RecallOnOpen | RecallOnDataAccess

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleInfo
    {
        public uint Attributes, CtLo, CtHi, AtLo, AtHi, WtLo, WtHi, VolumeSerial, SizeHigh, SizeLow, NumberOfLinks, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleInfo info);

    private static bool Io(Exception e) => e is IOException or UnauthorizedAccessException or ArgumentException
        or NotSupportedException or System.Security.SecurityException;

    private static bool Stable(F f)
    {
        try
        {
            var fi = new FileInfo(f.Path);
            return fi.Exists && (fi.Attributes & Bad) == 0 && fi.Length == f.Length && fi.LastWriteTimeUtc.Ticks == f.WrittenTicks;
        }
        catch (Exception e) when (Io(e)) { return false; }
    }

    // Opens only safe, unchanged, single-link regular files; null otherwise. Never touches offline/cloud files.
    private static FileStream? Open(F f, out (uint, uint, uint) id)
    {
        id = default;
        FileStream? fs = null;
        try
        {
            if (Scanner.Probe(f.Path) != true || !Stable(f)) return null;
            fs = new FileStream(f.Path, new FileStreamOptions
            {
                Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read,
                Options = FileOptions.SequentialScan, BufferSize = 0
            });
            if (!GetFileInformationByHandle(fs.SafeFileHandle, out var i) || i.NumberOfLinks != 1
                || ((FileAttributes)i.Attributes & Bad) != 0 || fs.Length != f.Length
                || File.GetLastWriteTimeUtc(fs.SafeFileHandle).Ticks != f.WrittenTicks)
            {
                fs.Dispose();
                return null;
            }
            id = (i.VolumeSerial, i.IndexHigh, i.IndexLow);
            return fs;
        }
        catch (Exception e) when (Io(e)) { fs?.Dispose(); return null; }
    }

    // Una muestra distinta descarta candidatos. Para confirmarlos siempre se lee el archivo completo.
    private static string? Sample(F file, byte[] buffer, CancellationToken token)
    {
        const int portion = 32768;
        using var input = Open(file, out _);
        if (input == null) return null;
        try
        {
            input.ReadExactly(buffer, 0, portion);
            token.ThrowIfCancellationRequested();
            input.Position = file.Length - portion;
            input.ReadExactly(buffer, portion, portion);
            return Stable(file) ? Convert.ToHexString(SHA256.HashData(buffer.AsSpan(0, 2 * portion))) : null;
        }
        catch (Exception e) when (Io(e)) { return null; }
    }

    private static int ReadFull(Stream s, byte[] buf)
    {
        int n = 0, r;
        while (n < buf.Length && (r = s.Read(buf, n, buf.Length - n)) > 0) n += r;
        return n;
    }

    private static string? Hash(F f, byte[] buf, HashSet<(uint, uint, uint)> ids, CancellationToken token)
    {
        try
        {
            using var fs = Open(f, out var id);
            if (fs is null || !ids.Add(id)) return null; // unreadable, unsafe, or same physical file seen twice
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            int n;
            while ((n = fs.Read(buf, 0, buf.Length)) > 0)
            {
                token.ThrowIfCancellationRequested();
                sha.AppendData(buf, 0, n);
            }
            return Stable(f) ? Convert.ToHexString(sha.GetHashAndReset()) : null;
        }
        catch (Exception e) when (Io(e)) { return null; }
    }

    // true = identical bytes, false = different, null = a file failed (already reported via skip).
    private static bool? SameBytes(F a, F b, byte[] b1, byte[] b2, CancellationToken token, Action<string> skip)
    {
        using var fa = Open(a, out _);
        using var fb = Open(b, out _);
        if (fa is null || fb is null)
        {
            if (fa is null) skip(a.Path);
            if (fb is null) skip(b.Path);
            return null;
        }
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int n1 = ReadFull(fa, b1), n2 = ReadFull(fb, b2);
                if (n1 != n2 || !b1.AsSpan(0, n1).SequenceEqual(b2.AsSpan(0, n2))) return Stable(a) && Stable(b) ? false : Fail(a, b, skip);
                if (n1 == 0) return Stable(a) && Stable(b) ? true : Fail(a,b,skip);
            }
        }
        catch (Exception e) when (Io(e)) { return Fail(a, b, skip); }
    }

    private static bool? Fail(F a, F b, Action<string> skip) { skip(a.Path); skip(b.Path); return null; }

    public static List<string[]> Find(IEnumerable<(string Path, long Length, long WrittenTicks)> files, List<string> skipped,
        CancellationToken token, IProgress<string>? progress)
    {
        var result = new List<string[]>();
        var bad = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Skip(string p)
        {
            if (!bad.Add(p)) return;
            skipped.Add(p);
            progress?.Report($"Omitido (ilegible, modificado o no seguro): {p}");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var groups = files.Where(f => f.Length > 0 && !string.IsNullOrWhiteSpace(f.Path) && seen.Add(f.Path))
            .GroupBy(f => f.Length).Where(g => g.Skip(1).Any()).ToList();
        var ids = new HashSet<(uint, uint, uint)>();
        byte[] b1 = new byte[BufSize], b2 = new byte[BufSize];
        int done = 0;

        foreach (var group in groups)
        {
            token.ThrowIfCancellationRequested();
            progress?.Report($"Calculando SHA-256 de {group.Count()} archivos de {group.Key:N0} bytes ({++done}/{groups.Count})...");
            IEnumerable<F> candidates = group;
            if (group.Key >= 2 * 1024 * 1024)
            {
                var samples = new Dictionary<string, List<F>>();
                foreach (var file in group)
                {
                    token.ThrowIfCancellationRequested();
                    string? key = Sample(file,b1,token);
                    if (key == null) { Skip(file.Path); continue; }
                    if (!samples.TryGetValue(key,out var bucket)) samples[key] = bucket = [];
                    bucket.Add(file);
                }
                candidates = samples.Values.Where(bucket => bucket.Count > 1).SelectMany(bucket => bucket);
            }
            var byHash = new Dictionary<string, List<F>>();
            foreach (var f in candidates)
            {
                token.ThrowIfCancellationRequested();
                var h = Hash(f, b1, ids, token);
                if (h is null) { Skip(f.Path); continue; }
                if (!byHash.TryGetValue(h, out var list)) byHash[h] = list = new List<F>();
                list.Add(f);
            }

            foreach (var list in byHash.Values.Where(l => l.Count > 1))
            {
                var classes = new List<List<F>>();
                foreach (var f in list)
                {
                    bool placed = false;
                    for (int i = 0; i < classes.Count && !placed; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        var same = SameBytes(classes[i][0], f, b1, b2, token, Skip);
                        if (same == true) { classes[i].Add(f); placed = true; }
                        else if (same is null)
                        {
                            if (bad.Contains(f.Path)) placed = true; // current file failed: drop it
                            else { classes.RemoveAt(i); i--; }        // representative failed: drop its class
                        }
                    }
                    if (!placed) classes.Add(new List<F> { f });
                }

                foreach (var cls in classes.Where(c => c.Count > 1))
                {
                    var ok = new List<string>();
                    foreach (var f in cls)
                    {
                        token.ThrowIfCancellationRequested();
                        if (bad.Contains(f.Path)) continue;
                        if (Stable(f)) ok.Add(f.Path); else Skip(f.Path); // final stability re-check
                    }
                    if (ok.Count > 1) result.Add(ok.ToArray());
                }
            }
        }
        progress?.Report($"Verificación completa: {result.Count} grupos de duplicados, {bad.Count} archivos omitidos.");
        return result;
    }
}
