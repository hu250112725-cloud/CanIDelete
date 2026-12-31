using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;

namespace CanIDelete;

internal static class Premiere
{
    private const long MaxBytes = 64L * 1024 * 1024;
    private static readonly char[] Invalid = "<>\"|*?\r\n\t\0".ToCharArray();

    public static IEnumerable<string> Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("La ruta del proyecto de Premiere está vacía.", nameof(path));
        var found = new List<string>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        LimitStream? limit = null;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, FileOptions.SequentialScan);
            bool gzip = file.ReadByte() == 0x1F && file.ReadByte() == 0x8B;
            file.Position = 0;
            using var gz = gzip ? new GZipStream(file, CompressionMode.Decompress, true) : null;
            limit = new LimitStream(gz ?? (Stream)file);
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                CloseInput = false,
                IgnoreComments = true,
                IgnoreWhitespace = true,
                IgnoreProcessingInstructions = true
            };
            using var xml = XmlReader.Create(limit, settings);
            string? current = null;
            while (xml.Read())
            {
                switch (xml.NodeType)
                {
                    case XmlNodeType.Element:
                        current = !xml.IsEmptyElement && IsPathElement(xml.LocalName) ? xml.LocalName : null;
                        break;
                    case XmlNodeType.EndElement:
                        current = null;
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA when current is not null && LooksLikePath(xml.Value):
                        // Las rutas relativas se conservan: pueden apuntar a otro archivo si el proyecto se movió.
                        if (keys.Add(Key(xml.Value))) found.Add(xml.Value);
                        break;
                }
            }
        }
        catch (Exception) when (limit?.Exceeded == true)
        {
            throw new InvalidDataException("El proyecto de Premiere supera el límite de 64 MiB descomprimidos y no se leerá.");
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new FileNotFoundException($"No se encontró el proyecto de Premiere: {path}", path, ex);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            throw new ArgumentException($"La ruta del proyecto de Premiere no es válida: {path}", nameof(path), ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException($"No hay permiso para leer el proyecto de Premiere: {path}", ex);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("El archivo gzip del proyecto de Premiere está dañado o es inválido.", ex);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"El proyecto de Premiere no es un XML válido, o contiene DTD o entidades no permitidas (línea {ex.LineNumber}, posición {ex.LinePosition}).", ex);
        }
        catch (IOException ex)
        {
            throw new IOException($"No se pudo leer el proyecto de Premiere: {path}", ex);
        }
        return found;
    }

    private static bool IsPathElement(string name) =>
        name.EndsWith("Path", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith("Url", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith("Uri", StringComparison.OrdinalIgnoreCase);

    private static bool LooksLikePath(string value)
    {
        var t = value.Trim();
        if (t.Length == 0 || t.Length > 32767 || t.IndexOfAny(Invalid) >= 0) return false;
        if (t.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return t.Length > 5;
        if (t.Length > 2 && char.IsAsciiLetter(t[0]) && t[1] == ':' && t[2] is '\\' or '/') return true;
        if (t[0] is '\\' or '/') return t.Length > 1;
        var name = t[(t.LastIndexOfAny(['\\', '/']) + 1)..];
        var dot = name.LastIndexOf('.');
        var ext = dot > 0 ? name[(dot + 1)..] : string.Empty;
        return ext.Length is > 0 and <= 5 && ext.All(char.IsAsciiLetterOrDigit) && ext.Any(char.IsAsciiLetter);
    }

    private static string Key(string value)
    {
        var t = value.Trim();
        if (Uri.TryCreate(t, UriKind.Absolute, out var uri) && uri.IsFile) t = uri.LocalPath;
        return t.Replace('\\', '/');
    }

    private sealed class LimitStream(Stream inner) : Stream
    {
        private long _total;
        public bool Exceeded { get; private set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = inner.Read(buffer, offset, count);
            _total += n;
            if (_total > MaxBytes) { Exceeded = true; throw new InvalidDataException(); }
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
