using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using ZstdSharp;
using ZstdSharp.Unsafe;

namespace CanIDelete;

// Partial reader. Inspect only asset ID blocks, never script bodies, mesh data or pixel buffers.
internal static class Blender
{
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    public static IEnumerable<string> Read(string path, CancellationToken token)
    {
        using var file = File.OpenRead(path);
        var magic = new byte[4];
        file.ReadExactly(magic);
        file.Position = 0;
        using var zstd = magic.AsSpan().SequenceEqual(new byte[] { 40, 181, 47, 253 }) ? new DecompressionStream(file) : null;
        zstd?.SetParameter(ZSTD_dParameter.ZSTD_d_windowLogMax, 27);
        using var gz = magic[0] == 31 && magic[1] == 139 ? new GZipStream(file, CompressionMode.Decompress) : null;
        Stream stream = zstd ?? (Stream?)gz ?? file;
        var header = new byte[32];
        stream.ReadExactly(header, 0, 12);
        var spec = Encoding.ASCII.GetString(header, 0, 12);
        bool large = spec == "BLENDER17-01";
        if (!large && !spec.StartsWith("BLENDER-v") && !spec.StartsWith("BLENDER_v"))
            throw new InvalidDataException("Cabecera de Blender no compatible.");
        if (large) { stream.ReadExactly(header, 12, 5); if (header[12] != 'v') throw new InvalidDataException("Orden de bytes no compatible."); }
        int size = large ? 32 : spec[7] == '-' ? 24 : 20;
        byte[] scratch = new byte[65536];
        long remaining = 1024L * 1024 * 1024;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            stream.ReadExactly(header, 0, size);
            string id = Encoding.ASCII.GetString(header, 0, 4).TrimEnd('\0');
            if (id == "ENDB") break;
            long bytes = large ? BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(16)) : BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
            if (bytes < 0 || (remaining -= bytes + size) < 0) throw new InvalidDataException("Bloque inválido o proyecto superior a 1 GiB.");
            if (id is "IM" or "LI" or "SO" or "VF" or "MC" or "CF" or "VO" or "CL")
            {
                int n = (int)Math.Min(bytes, scratch.Length);
                stream.ReadExactly(scratch, 0, n);
                bytes -= n;
                // File paths in fixed-width character fields. Ignore the ID name and stale bytes after NUL.
                for (int i = 64; i + 3 < n; i += 4)
                {
                    if (!(scratch[i] == '/' && scratch[i + 1] == '/' ||
                        char.IsAsciiLetter((char)scratch[i]) && scratch[i + 1] == ':' && (scratch[i + 2] == '\\' || scratch[i + 2] == '/'))) continue;
                    int end = Array.IndexOf(scratch, (byte)0, i, Math.Min(4096, n - i));
                    if (end <= i + 2) continue;
                    string raw;
                    try { raw = Utf8.GetString(scratch, i, end - i); } catch (DecoderFallbackException) { continue; }
                    if (raw.IndexOfAny(['\r', '\n', '\t', '*', '?', '|']) < 0)
                    {
                        yield return raw.StartsWith("//", StringComparison.Ordinal) ? raw[2..] : raw;
                        break;
                    }
                }
            }
            while (bytes > 0)
            {
                token.ThrowIfCancellationRequested();
                int n = (int)Math.Min(bytes, scratch.Length);
                stream.ReadExactly(scratch, 0, n);
                bytes -= n;
            }
        }
    }
}
