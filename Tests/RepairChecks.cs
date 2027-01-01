using CanIDelete;
using System.IO;
using System.Text;
using System.Text.Json;

static class RepairChecks
{
    public static void Run(Action<bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("CanIDelete-Repair-").FullName;
        string P(string f) => Path.Combine(folder, f);
        void MustFail(Action action, string name)
        {
            try { action(); } catch (IOException) { check(true, name); return; }
            throw new Exception("Operación no bloqueada: " + name);
        }
        Directory.CreateDirectory(P("Recursos nuevos"));
        var missing = P("Anexo.md");
        var src = P("inicio.md");
        var copy = P(@"Recursos nuevos\Anexo.md");
        var extra = P(@"Recursos nuevos\Anexo (1).md");
        File.WriteAllText(copy, "encontrado");
        File.WriteAllText(extra, "otro");
        File.WriteAllText(P("Anexo.png"), "otro formato");
        File.WriteAllText(P("Anexo_v2.md"), "otra versión");
        const string content = "Texto Anexo.md\r\n[uno](Anexo.md?a=2#título) y ![dos](<Anexo.md> \"título\")\r\n";
        File.WriteAllText(src, content, new UTF8Encoding(true));
        var initial = File.ReadAllBytes(src);
        var memory = new ScanCache();
        Report Run() => Scanner.Run(copy, folder, default, session: memory);
        var first = Run();
        var options = first.Candidates.Suggest(missing, src);
        check(options.Count == 3 && options.First().Exact && options.First().Path == copy &&
              options.Skip(1).All(x => !x.Exact), "sugerencias ordenadas por nombre exacto, copia y versión");
        check(!JsonSerializer.Serialize(first).Contains("Anexo_v2"), "no exportar índice de nombres");
        var again = Run();
        check(first.Reused == 0 && again.Reused == first.Parsed && again.Broken.Count == 1, "caché reutiliza enlaces sin perder ausencias");
        File.WriteAllText(missing, "ha vuelto");
        check(!Run().Broken.Any(), "revalidación del destino después de reaparecer");
        File.Delete(missing);
        var preview = RepairPlan.Preview(src, missing, copy);
        check(preview.Count == 2 && preview.After == "Recursos%20nuevos/Anexo.md?a=2#título", "vista previa con espacios, consulta y fragmento");
        preview.SaveCopy();
        check(File.ReadAllBytes(preview.CopyPath).AsSpan().StartsWith(Encoding.UTF8.Preamble)
            && File.ReadAllText(preview.CopyPath) == "Texto Anexo.md\r\n[uno](Recursos%20nuevos/Anexo.md?a=2#título) y ![dos](<Recursos%20nuevos/Anexo.md> \"título\")\r\n"
            && initial.SequenceEqual(File.ReadAllBytes(src)), "copia preserva BOM, CRLF, texto y original");
        MustFail(preview.SaveCopy, "no sobrescribir copias");
        var plan = RepairPlan.Preview(src, missing, copy);
        check(plan.CopyPath != preview.CopyPath && Run().Matches.Any(e => e.Source == preview.CopyPath), "nombre nuevo y análisis de copia corregida");
        File.WriteAllText(src, content.Replace("Anexo", "Anexa"), new UTF8Encoding(true));
        MustFail(plan.SaveCopy, "original modificado tras la vista previa");
        check(Run().Broken.Any(e => e.Destination == P("Anexa.md")), "invalidación del documento modificado con igual tamaño");
        memory.Clear();
        check(Run().Reused == 0, "análisis completo bajo demanda");
        File.WriteAllText(src, content);
        var stale = RepairPlan.Preview(src, missing, copy);
        File.WriteAllText(missing, "reaparece");
        MustFail(stale.SaveCopy, "rechazo si el destino original reaparece");
        File.Delete(missing);
        var css = P("hoja.css");
        File.WriteAllText(css, "a{background:url('Anexo.md')}");
        var cssFix = RepairPlan.Preview(css, missing, copy);
        cssFix.SaveCopy();
        check(Readers.Read(cssFix.CopyPath).Single() == "Recursos%20nuevos/Anexo.md", "reparación CSS");
        var html = P("pagina.html");
        File.WriteAllText(html, "<a href='Anexo.md?x=4&amp;y=5' data-href='Anexo.md'>Anexo.md</a>");
        var htmlFix = RepairPlan.Preview(html, missing, copy);
        htmlFix.SaveCopy();
        check(File.ReadAllText(htmlFix.CopyPath) == "<a href='Recursos%20nuevos/Anexo.md?x=4&amp;y=5' data-href='Anexo.md'>Anexo.md</a>", "HTML conserva entidades y atributos ajenos");
        File.WriteAllText(html, "<base href='rel/'><img src='Anexo.md'>");
        MustFail(() => RepairPlan.Preview(html, missing, copy), "rechazo de base HTML");
        foreach (var ext in new[] { ".markdown", ".mdown", ".mdx", ".qmd", ".rmd", ".scss", ".sass", ".less", ".vue", ".astro", ".svelte", ".xhtml" })
        {
            string entry = P("plantilla" + ext);
            string template = ext switch
            {
                ".scss" or ".sass" or ".less" => "a{background:url('Anexo.md')}",
                ".vue" or ".astro" or ".svelte" or ".xhtml" => "<a href='Anexo.md'>Anexo</a>",
                _ => "[Anexo](Anexo.md)"
            };
            File.WriteAllText(entry,template);
            var fixedLink = RepairPlan.Preview(entry,missing,copy);
            fixedLink.SaveCopy();
            check(File.ReadAllText(entry) == template && Readers.Read(fixedLink.CopyPath).Single() == "Recursos%20nuevos/Anexo.md",
                "reconexión en copia sin alterar original " + ext);
        }
        File.WriteAllText(src, content, Encoding.Unicode);
        MustFail(() => RepairPlan.Preview(src, missing, copy), "no convertir codificaciones implícitamente");
    }
}
