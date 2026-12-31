using System.IO;
using System.Text;
using CanIDelete;
static class ReleaseChecks
{
    public static void Run(Action<bool, string> check)
    {
        string temp = Directory.CreateTempSubdirectory("CanIDelete-Extra-").FullName;
        string p(string name) => Path.Combine(temp, name);
        File.WriteAllText(p("café.txt"), "prueba");
        File.WriteAllText(p("otro.dat"), "prueba");
        File.WriteAllBytes(p("mal.lnk"), new byte[65]);
        using (var b = new BinaryWriter(File.Create(p("simple.lnk"))))
        {
            b.Write(76);
            b.Write(new Guid("00021401-0000-0000-C000-000000000046").ToByteArray());
            b.Write(0x88);
            b.Write(new byte[52]);
            b.Write((ushort)8);
            b.Write(Encoding.Unicode.GetBytes("café.txt"));
        }
        var report = Scanner.Run(p("café.txt"), temp, default);
        check(report.Matches.Count == 1 && report.Warnings.Count == 1, "acceso directo relativo Unicode y enlace truncado");
        check(report.OmittedFormats.Count == 1 && report.Unsupported == 1 && report.Coverage[".txt"].Partial == 1, "resumen de extensiones omitidas");
        check(Scanner.Resolve(p("pagina.html"), "file://remoto/archivo.txt") == null && Scanner.Resolve(p("pagina.html"), "contenido.txt:meta") == null, "destinos remotos y flujos alternativos ignorados");
        File.WriteAllText(p("vector.svg"), """<svg xmlns="http://www.w3.org/2000/svg"><image href="café.txt"/><use href="#interno"/></svg>""");
        check(Scanner.Run(p("café.txt"), temp, default).Matches.Count == 2, "SVG con href local y fragmento interno");
        File.WriteAllText(p("ejemplo.html"), """
        <!-- <img src="old.jpg"> -->
        <script src="main.js">open.href = app; const snippet = '<img src="x.png">';</script>
        <a data-href="skip.txt" title="href=skip" HREF='café.txt?x=1'>href="ignore"</a>
        <textarea><img src="omit.png"></textarea>
        """);
        check(Readers.Read(p("ejemplo.html")).SequenceEqual(new[] { "main.js", "café.txt?x=1" }), "HTML ignora scripts, comentarios y texto, conserva src y href");
        var sample = Path.GetFullPath("obj/AdobeSamples");
        if (!File.Exists(Path.Combine(sample, "placed.psb"))) return;
        string linked = Path.Combine(sample, "linked-layer.png");
        var actual = Scanner.Run(Path.Combine(sample, "test.prproj"), sample, default);
        foreach (var warning in actual.Warnings) Console.WriteLine(warning.Title + " / " + warning.Detail);
        check(!actual.Warnings.Any(w => w.Source.EndsWith(".psb") || w.Source.EndsWith(".psd")), "proyectos Photoshop públicos aceptados");
        check(actual.Edges.Any(e => e.Source.EndsWith("placed.psb") && e.Destination == linked) &&
              actual.Edges.Any(e => e.Source.EndsWith("placed.psd") && e.Destination == linked), "referencia externa real en PSD y PSB");
        check(actual.Edges.Where(e => e.Source.EndsWith("test.prproj") && e.Destination.EndsWith(".webm")).Select(e => Path.GetFileName(e.Destination)).Distinct().Count() == 3, "Premiere real con tres nombres de medios");
    }
}
