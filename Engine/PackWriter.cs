using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Threading;

namespace CanIDelete;

[SupportedOSPlatform("windows")]
internal static class PackWriter
{
    // Reparse, offline y marcadores de nube (RecallOnOpen = 0x40000, RecallOnDataAccess = 0x400000).
    private const FileAttributes Bad = FileAttributes.ReparsePoint | FileAttributes.Offline | (FileAttributes)0x440000;
    private static readonly Regex Reserved = new(@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\..*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static void Save(string root, IReadOnlyList<(string Path, long Length, long WrittenTicks)> files, string destination, CancellationToken token, IProgress<string>? progress)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Esta función solo está disponible en Windows.");
        ArgumentNullException.ThrowIfNull(files);
        if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(destination)) throw new ArgumentException("La carpeta raíz y el destino son obligatorios.");
        string rootFull = LocalDir(root, "La carpeta raíz");
        string prefix = rootFull.EndsWith('\\') ? rootFull : rootFull + "\\";
        if (files.Count == 0 || !Path.GetExtension(destination).Equals(".zip",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Elige archivos y un destino ZIP.");
        string dest = Path.GetFullPath(destination);
        string destDir = Path.GetDirectoryName(dest) ?? throw new IOException("El destino no es válido.");
        LocalDir(destDir, "La carpeta de destino");
        CheckSegment(Path.GetFileName(dest), dest);
        if (File.Exists(dest) || Directory.Exists(dest)) throw new IOException("El archivo de destino ya existe. Elige un nombre diferente.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var okDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<(string Full, string Name, long Len, long Ticks)>();
        foreach (var f in files)
        {
            token.ThrowIfCancellationRequested();
            if (f.Length < 0 || f.WrittenTicks < 0 || f.WrittenTicks > DateTime.MaxValue.Ticks) throw new ArgumentException($"Datos de instantánea inválidos: {f.Path}");
            var (name, full) = Resolve(f.Path, rootFull, prefix, okDirs);
            var parts = name.Split('/');
            var pre = new List<string>();
            for (int i = 0; i < parts.Length - 1; i++) pre.Add(string.Join('/', parts.Take(i + 1)));
            if (names.Contains(name) || dirs.Contains(name) || pre.Any(names.Contains))
            {
                throw new IOException($"El nombre {name} colisiona con otra entrada.");
            }
            names.Add(name);
            dirs.UnionWith(pre);
            items.Add((full, name, f.Length, f.WrittenTicks));
        }

        long total = items.Sum(i => i.Len), done = 0;
        string temp = Path.Combine(destDir, $".{Path.GetFileName(dest)}.{Guid.NewGuid():N}.tmp");
        bool created = false, moved = false;
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.None))
            {
                created = true;
                var buf = new byte[81920];
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: true))
                    foreach (var it in items)
                    {
                        token.ThrowIfCancellationRequested();
                        AddFile(zip, it.Full, it.Name, it.Len, it.Ticks, buf, token, progress, ref done, total);
                    }
                fs.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, dest, false);
            moved = true;
        }
        finally
        {
            if (created && !moved) { try { File.Delete(temp); } catch { } }
        }
    }

    private static void AddFile(ZipArchive zip, string path, string name, long len, long ticks, byte[] buf, CancellationToken token, IProgress<string>? progress, ref long done, long total)
    {
        if (PackPlan.Excluded(path) || Scanner.Probe(path) != true) throw new IOException($"El archivo no existe, no es local o no es confiable: {path}");
        var info = new FileInfo(path);
        if ((info.Attributes & Bad) != 0 || info.Length != len || info.LastWriteTimeUtc.Ticks != ticks) throw new IOException($"El archivo cambió o no es seguro: {path}");
        using var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
        if (Scanner.Probe(path) != true) throw new IOException($"El archivo dejó de ser confiable: {path}");
        Verify(src, path, len, ticks);
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        var t = new DateTime(ticks, DateTimeKind.Utc);
        entry.LastWriteTime = t < new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc) || t > new DateTime(2107, 12, 31, 0, 0, 0, DateTimeKind.Utc)
            ? new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero) : new DateTimeOffset(t);
        using var dst = entry.Open();
        long read = 0;
        int n;
        while ((n = src.Read(buf, 0, buf.Length)) > 0)
        {
            token.ThrowIfCancellationRequested();
            read += n;
            if (read > len) throw new IOException($"El archivo creció durante la lectura: {path}");
            dst.Write(buf, 0, n);
            done += n;
            if (read == len || read % (81920 * 32) == 0) progress?.Report($"{done} de {total} bytes: {name}");
        }
        if (read != len) throw new IOException($"El archivo cambió durante la lectura: {path}");
        Verify(src, path, len, ticks);
    }

    private static void Verify(FileStream s, string path, long len, long ticks)
    {
        if (s.Length != len || File.GetLastWriteTimeUtc(s.SafeFileHandle).Ticks != ticks) throw new IOException($"El archivo cambió respecto a la instantánea: {path}");
    }

    private static (string Name, string Full) Resolve(string raw, string rootFull, string prefix, HashSet<string> okDirs)
    {
        if (string.IsNullOrWhiteSpace(raw) || !Path.IsPathFullyQualified(raw) || raw.StartsWith(@"\\") || raw.StartsWith("//") || raw.Split('\\', '/').Contains(".."))
            throw new ArgumentException($"Ruta no permitida: {raw}");
        string full = Path.GetFullPath(raw);
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException($"La ruta está fuera de la carpeta raíz: {raw}");
        string rel = full[prefix.Length..];
        foreach (var part in rel.Split('\\')) CheckSegment(part, raw);
        for (string? d = Path.GetDirectoryName(full); d != null && d.Length >= rootFull.Length; d = Path.GetDirectoryName(d))
        {
            if (!okDirs.Add(d)) break;
            CheckDir(d, "La carpeta de origen");
        }
        return (rel.Replace('\\', '/'), full);
    }

    private static void CheckSegment(string part, string path)
    {
        if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Reserved.IsMatch(part))
            throw new ArgumentException($"Nombre no portable o inseguro en la ruta: {path}");
    }

    private static string LocalDir(string path, string what)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || path.StartsWith("//")) throw new IOException($"{what} debe ser una ruta local absoluta.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        bool network;
        try { network = new DriveInfo(Path.GetPathRoot(full)!).DriveType == DriveType.Network; } catch { network = true; }
        if (network) throw new IOException($"{what} no puede estar en una unidad de red.");
        CheckDir(full, what);
        return full;
    }

    private static void CheckDir(string dir, string what)
    {
        if (!Directory.Exists(dir) || Scanner.Probe(dir) != true || (File.GetAttributes(dir) & Bad) != 0)
            throw new IOException($"{what} no existe, no es local o es un punto de reanálisis/nube: {dir}");
    }
}
