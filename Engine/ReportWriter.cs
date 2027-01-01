using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;

namespace CanIDelete;

public static class ReportWriter
{
    public static void Save(string path, string root, Report report, string? moveParent, List<Impact>? simulation, string? renameTo = null)
    {
        var target = report.Target;
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        if (!path.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            JsonSerializer.Serialize(output, new { target, root, report, moveParent, renameTo, simulation },
                new JsonSerializerOptions { WriteIndented = true, IncludeFields = true });
            return;
        }

        using var page = new StreamWriter(output, new UTF8Encoding(false));
        string Short(string file) => Scanner.Inside(file, root) ? Path.GetRelativePath(root, file) : file;
        static string H(string s) => WebUtility.HtmlEncode(s);
        page.WriteLine("""
            <!doctype html><html lang="es"><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>CanIDelete · Informe de referencias</title>
            <style>
            body{font:15px/1.55 "Segoe UI",sans-serif;max-width:980px;margin:auto;padding:3vw;color:#152b40;overflow-wrap:anywhere}
            header{border-bottom:3px solid #067767;padding-bottom:15px}h1{font-size:1.7em;margin:.4em 0}
            b,h2{color:#006c60}h2{font-size:1.13em;margin:1.8em 0 .6em}small{color:#54677a}
            table{width:100%;border-collapse:collapse;text-align:left;table-layout:fixed}
            th,td{border-bottom:1px solid #d9e2ea;padding:8px;vertical-align:top}th{background:#f0f5f7}
            @media print{body{font-size:10pt}tr,h2{break-inside:avoid}h2{break-after:avoid}}
            </style></head><body><header>
            """);
        page.WriteLine($"<b>CanIDelete · Informe local</b><h1>{H(Short(target))}</h1>");
        if (report.IsAudit) page.WriteLine($"<p>Revisión del proyecto · {report.Contents.Count:N0} archivos · {report.Unlinked:N0} sin referencias internas. No se buscó fuera del proyecto.</p>");
        else page.WriteLine($"<p>Archivos de origen distintos: {report.SourceCount:N0} · Enlaces directos: {report.Matches.Count:N0} · Indirectos: {report.Indirect.Count:N0}</p>");
        page.WriteLine($"<p>Analizados: {report.Parsed:N0} (parciales: {report.Partial:N0}) · Sin lector: {report.Unsupported:N0} · Lectura fallida: {report.Failed:N0}</p>");
        page.WriteLine("<small>Las rutas del ámbito son relativas a la carpeta de búsqueda. El informe puede contener rutas privadas. La ausencia de enlaces detectados no garantiza que sea seguro borrar.</small></header>");
        void Table(string title, string left, string right, IEnumerable<(string A, string B)> rows)
        {
            using var items = rows.GetEnumerator();
            if (!items.MoveNext()) return;
            page.WriteLine($"<h2>{title}</h2><table><thead><tr><th>{left}</th><th>{right}</th></tr></thead><tbody>");
            do
            {
                var (a, b) = items.Current;
                page.WriteLine($"<tr><td>{H(a)}</td><td>{H(b)}</td></tr>");
            }
            while (items.MoveNext());
            page.WriteLine("</tbody></table>");
        }
        if (simulation != null)
            Table(renameTo != null ? "Simulación de cambio de nombre" : moveParent == null ? "Simulación de eliminación" : "Simulación de traslado", "Origen", "Resultado",
                simulation.Select(i => (Short(i.Source), i.Detail + " · " + Short(moveParent == null ? i.Destination : i.After))));
        Table("Referencias", "Origen", "Destino", report.Matches.Select(m => (Short(m.Source), Short(m.Destination))));
        Table("Indirectos", "Origen", "A través de", report.Indirect.Select(m => (Short(m.Source), Short(m.Via))));
        Table("Recursos", "Origen", "Destino", report.Outgoing.Select(m => (Short(m.Source), Short(m.Destination) + " · " + m.Detail)));
        Table("Contenido de la carpeta", "Archivo", "Referencias", report.Contents.Select(m => (Short(m.Source), m.Detail)));
        Table("Enlaces rotos en el análisis", "Origen", "Falta", report.Broken.Select(m => (Short(m.Source), Short(m.Destination))));
        Table("Avisos", "Elemento", "Detalle", report.Warnings.Select(m => (Short(m.Source), m.Detail + (m.Destination.Length > 0 ? " " + Short(m.Destination) : ""))));
        Table($"Espacio · {Storage.Size(report.TotalBytes)} en total · {Storage.Size(report.UnusedBytes)} sin referencias detectadas",
            "Tipo", "Tamaño lógico", report.Sizes.Select(f => (f.Category, $"{Storage.Size(f.Bytes)} en {f.Count:N0} archivos")));
        if (report.Duplicates is DuplicateResult copies)
        {
            page.WriteLine($"<p>Copias para revisar: {copies.ExtraCopies:N0} · {Storage.Size(copies.ReviewBytes)}. Los tamaños no garantizan espacio recuperable.</p>");
            Table("Duplicados verificados", "Archivo", "Uso", copies.Groups.SelectMany(g => g.Copies.Select(c =>
                (Short(c.Path), $"Grupo {g.Number:00} · {Storage.Size(g.Length)} · " + (c.Uses > 0 ? $"En uso por {c.Uses:N0}" : c.Review ? "Revisar" : "Conservar")))));
            Table("Archivos sin comparar", "Archivo", "Estado", copies.Skipped.Select(p => (Short(p),"No verificado")));
        }
        if (report.Delta is Changes delta)
        {
            page.WriteLine($"<p>Enlaces rotos nuevos: {delta.NewBroken:N0} · Ya no detectados: {delta.GoneBroken:N0}</p>");
            Table("Cambios desde el análisis anterior", "Archivo", "Cambio", delta.Files.Select(f =>
                (Short(f.Path), $"{f.Status} · {Storage.Size(f.Before)} → {Storage.Size(f.Length)}")));
        }
        Table("Cobertura", "Formato", "Estado", report.Coverage.Values.OrderByDescending(f => f.Total).Select(f => (f.Extension, f.Status)));
        page.WriteLine("</body></html>");
    }
}
