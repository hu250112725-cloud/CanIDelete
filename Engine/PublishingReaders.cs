using System;
using System.IO;
using System.Collections.Generic;
using System.IO.Compression;
using System.Xml;

namespace CanIDelete;

/// Lectores de dependencias externas estáticas de formatos de publicación/diagramas.
/// No abre referencias ni accede a la red; devuelve las cadenas URI/ruta sin procesar.
internal static class PublishingReaders
{
    private const long MaxArchive = 512L << 20; // 512 MiB
    private const long MaxXml = 16L << 20;      // 16 MiB de XML descomprimido (total)
    private const string XLink = "http://www.w3.org/1999/xlink";

    public static bool Supports(string ext) =>
        ext?.Trim().ToLowerInvariant() is ".idml" or ".sla" or ".sla.gz" or ".mm" or ".svgz" or ".kra" or ".drawio";

    public static IEnumerable<string> Read(string path)
    {
        var fi = new FileInfo(path);
        if (!fi.Exists) throw new FileNotFoundException($"No se encontró el archivo: {path}", path);
        if (fi.Length > MaxArchive) throw new ReaderError($"El archivo supera el máximo de 512 MiB: {path}");

        var res = new List<string>();
        var budget = new long[] { MaxXml }; // presupuesto compartido de XML descomprimido
        var ext = path.EndsWith(".sla.gz", StringComparison.OrdinalIgnoreCase) ? ".sla.gz" : Path.GetExtension(path).ToLowerInvariant();

        void Add(string? v)
        {
            if (!string.IsNullOrWhiteSpace(v) && !v.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) res.Add(v);
        }

        try
        {
            switch (ext)
            {
                case ".idml": // solo nodos <Link> reales (no incrustados) en Spreads/MasterSpreads
                    using (var zip = ZipFile.OpenRead(path))
                        foreach (var e in zip.Entries)
                            if (e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) &&
                                (e.FullName.StartsWith("Spreads/", StringComparison.OrdinalIgnoreCase) ||
                                 e.FullName.StartsWith("MasterSpreads/", StringComparison.OrdinalIgnoreCase)))
                                Scan(e.Open(), budget, false, r =>
                                {
                                    if (r.LocalName == "Link" && r.GetAttribute("StoredState") != "Embedded")
                                        Add(r.GetAttribute("LinkResourceURI"));
                                });
                    break;

                case ".sla":
                case ".sla.gz":
                    Stream sla = File.OpenRead(path);
                    if (ext == ".sla.gz") sla = new GZipStream(sla, CompressionMode.Decompress);
                    Scan(sla, budget, false, r =>
                    {
                        if (r.LocalName is "PAGEOBJECT" or "MASTEROBJECT" or "FRAMEOBJECT") Add(r.GetAttribute("PFILE"));
                    });
                    break;

                case ".mm": // FreeMind / Freeplane
                    Scan(File.OpenRead(path), budget, false, r =>
                    {
                        if (r.LocalName == "node") Add(r.GetAttribute("LINK"));
                    });
                    break;

                case ".svgz":
                    Scan(new GZipStream(File.OpenRead(path), CompressionMode.Decompress), budget, false, r =>
                    {
                        if (r.LocalName is not ("image" or "feImage" or "use" or "script")) return;
                        Add(r.GetAttribute("href"));
                        Add(r.GetAttribute("href", XLink));
                    });
                    break;

                case ".kra":
                    using (var zip = ZipFile.OpenRead(path))
                    {
                        var main = zip.GetEntry("maindoc.xml")
                            ?? throw new ReaderError($"Falta maindoc.xml dentro del archivo Krita: {path}");
                        // maindoc.xml de Krita incluye DOCTYPE: se ignora (sin resolver, sin expansión de entidades).
                        Scan(main.Open(), budget, true, r =>
                        {
                            if (r.LocalName == "layer" && r.GetAttribute("nodetype") == "filelayer") Add(r.GetAttribute("source"));
                        });
                    }
                    break;

                case ".drawio": // solo XML sin comprimir; los diagramas comprimidos no se leen
                    Scan(File.OpenRead(path), budget, false, r =>
                    {
                        if (r.LocalName != "mxCell") return;
                        var style = r.GetAttribute("style");
                        if (style is null) return;
                        foreach (var part in style.Split(';'))
                            if (part.StartsWith("image=", StringComparison.Ordinal) &&
                                !part.StartsWith("image=img/", StringComparison.Ordinal)) // img/ = biblioteca interna
                                Add(part[6..]);
                    });
                    break;

                default:
                    throw new NotSupportedException($"Formato no compatible: {ext}");
            }
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException)
        {
            throw new ReaderError($"No se pudo leer '{path}': archivo comprimido o XML no válido ({ex.Message})", ex);
        }
        return res;
    }

    private static void Scan(Stream raw, long[] budget, bool ignoreDtd, Action<XmlReader> onElement)
    {
        using var s = new Counter(raw, budget);
        var cfg = new XmlReaderSettings
        {
            DtdProcessing = ignoreDtd ? DtdProcessing.Ignore : DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxXml,
            IgnoreComments = true,
            IgnoreWhitespace = true
        };
        using var r = XmlReader.Create(s, cfg);
        while (r.Read())
            if (r.NodeType == XmlNodeType.Element) onElement(r);
    }

    private sealed class ReaderError(string message, Exception? inner = null) : IOException(message, inner);

    /// Cuenta los bytes descomprimidos realmente leídos y aborta al superar el presupuesto total.
    private sealed class Counter(Stream inner, long[] left) : Stream
    {
        private int Take(int n)
        {
            if (n > 0 && (left[0] -= n) < 0) throw new ReaderError("El XML descomprimido supera el máximo total de 16 MiB.");
            return n;
        }
        public override int Read(byte[] buffer, int offset, int count) => Take(inner.Read(buffer, offset, count));
        public override int Read(Span<byte> buffer) => Take(inner.Read(buffer));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException("Flujo sin búsqueda.");
        public override long Position { get => throw new NotSupportedException("Flujo sin búsqueda."); set => throw new NotSupportedException("Flujo sin búsqueda."); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("Flujo sin búsqueda.");
        public override void SetLength(long value) => throw new NotSupportedException("Flujo de solo lectura.");
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("Flujo de solo lectura.");
        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
