using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace CanIDelete;

/// <summary>
/// Lector pasivo de accesos directos .lnk (MS-SHLLINK). Solo analiza bytes: no usa COM,
/// no accede a red ni al destino, no ejecuta nada y no expande variables de entorno.
/// Límites: solo LinkInfo local (LocalBasePath + sufijo) o RelativePath de StringData.
/// Se ignoran IDList, ExtraData, argumentos, icono y directorio de trabajo.
/// </summary>
internal static class Shortcut
{
    private const int MaxBytes = 4 * 1024 * 1024; // Límite de tamaño del archivo (4 MiB).
    private const int HeaderSize = 0x4C;          // Tamaño fijo de ShellLinkHeader.

    // CLSID 00021401-0000-0000-C000-000000000046 en formato binario (GUID little-endian).
    private static readonly byte[] LinkClsid =
        { 0x01, 0x14, 0x02, 0x00, 0, 0, 0, 0, 0xC0, 0, 0, 0, 0, 0, 0, 0x46 };

    // Página ANSI del sistema actual. Limitación: puede diferir de la del equipo que creó el .lnk.
    private static readonly Lazy<Encoding> Ansi = new(() =>
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding((int)GetACP());
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            return Encoding.Latin1; // Respaldo conservador si la página no está disponible.
        }
    });

    [DllImport("kernel32.dll")]
    private static extern uint GetACP();

    /// <summary>Devuelve la ruta local absoluta o relativa, sin normalizar ni comprobar.</summary>
    public static string Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var file = File.OpenRead(path);
        if (file.Length > MaxBytes) throw Bad("El acceso directo supera el límite de 4 MiB.");
        byte[] bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        ReadOnlySpan<byte> d = bytes;
        if (d.Length < HeaderSize || U32(d, 0) != HeaderSize || !d.Slice(4, 16).SequenceEqual(LinkClsid))
            throw Bad("El archivo no es un acceso directo .lnk válido o no es compatible.");

        long flags = U32(d, 20);
        long pos = HeaderSize;
        bool unicodeStrings = (flags & 0x80) != 0;

        // HasLinkTargetIDList: se omite por completo (no se interpreta ni se resuelve).
        if ((flags & 0x01) != 0)
        {
            long idSize = U16(d, pos);
            Slice(d, pos + 2, idSize);
            pos += 2 + idSize;
        }

        string? absolute = null;
        if ((flags & 0x02) != 0) // HasLinkInfo
        {
            long size = U32(d, pos);
            ReadOnlySpan<byte> li = Slice(d, pos, size); // Los offsets son relativos a LinkInfo.
            pos += size;
            long headerSize = U32(li, 4), linkInfoFlags = U32(li, 8);
            if (size < 0x1C || headerSize < 0x1C || headerSize > size)
                throw Bad("La estructura LinkInfo del acceso directo no es válida.");
            if ((linkInfoFlags & 0x02) != 0) // CommonNetworkRelativeLink: recurso de red.
                throw Bad("No se admiten accesos directos que apuntan a recursos de red.");
            if ((linkInfoFlags & 0x01) != 0) // VolumeIDAndLocalBasePath
            {
                // Se prefieren los campos Unicode cuando existen; si no, ANSI de Windows.
                bool uni = headerSize >= 0x24 && U32(li, 28) != 0;
                string basePath = Z(li, U32(li, uni ? 28 : 16), uni);
                long suffixOffset = U32(li, uni ? 32 : 24);
                absolute = basePath + (suffixOffset == 0 ? "" : Z(li, suffixOffset, uni));
            }
        }

        string? result = absolute;
        if (result is null)
        {
            // StringData en orden fijo: Name, RelativePath, WorkingDir, Arguments, IconLocation.
            foreach (uint bit in new uint[] { 0x04, 0x08 })
            {
                if ((flags & bit) == 0) continue;
                long len = U16(d, pos) * (unicodeStrings ? 2L : 1L); // Longitud en caracteres.
                ReadOnlySpan<byte> s = Slice(d, pos + 2, len);
                pos += 2 + len;
                if (bit == 0x08)
                    result = (unicodeStrings ? Encoding.Unicode : Ansi.Value).GetString(s);
            }
        }

        if (string.IsNullOrEmpty(result) || result.Contains('\0'))
            throw Bad("El acceso directo no contiene una ruta local ni relativa utilizable.");
        if (result.StartsWith(@"\\", StringComparison.Ordinal) || result.StartsWith("//", StringComparison.Ordinal))
            throw Bad("No se admiten rutas UNC ni de red.");
        if (result.Contains('%') && result.IndexOf('%', result.IndexOf('%') + 1) >= 0)
            throw Bad("No se evalúan variables de entorno en los accesos directos.");
        return result;
    }

    private static InvalidDataException Bad(string message) => new(message);

    private static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> s, long offset, long length)
    {
        if (offset < 0 || length < 0 || offset + length > s.Length)
            throw Bad("El acceso directo está truncado o contiene desplazamientos fuera de rango.");
        return s.Slice((int)offset, (int)length);
    }

    private static long U16(ReadOnlySpan<byte> s, long o)
    {
        ReadOnlySpan<byte> b = Slice(s, o, 2);
        return b[0] | (b[1] << 8);
    }

    private static long U32(ReadOnlySpan<byte> s, long o)
    {
        ReadOnlySpan<byte> b = Slice(s, o, 4);
        return (uint)(b[0] | (b[1] << 8) | (b[2] << 16) | (b[3] << 24));
    }

    // Cadena terminada en nulo: UTF-16LE (alineada de 2 en 2) o ANSI de Windows.
    private static string Z(ReadOnlySpan<byte> s, long offset, bool unicode)
    {
        if (offset < U32(s, 4) || offset >= s.Length) throw Bad("Referencia fuera de LinkInfo.");
        ReadOnlySpan<byte> t = s[(int)offset..];
        int n;
        if (unicode)
        {
            for (n = 0; n + 1 < t.Length && (t[n] | t[n + 1]) != 0; n += 2) { }
            if (n + 1 >= t.Length) throw Bad("Cadena Unicode sin terminador en LinkInfo.");
            return Encoding.Unicode.GetString(t[..n]);
        }
        n = t.IndexOf((byte)0);
        if (n < 0) throw Bad("Cadena ANSI sin terminador en LinkInfo.");
        return Ansi.Value.GetString(t[..n]);
    }
}
