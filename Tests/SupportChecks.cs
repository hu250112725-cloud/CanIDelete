using System.IO;
using System.IO.Compression;
using System.Text;
using CanIDelete;

static class SupportChecks
{
    public static void Run(Action<bool, string> check)
    {
        string dir = Directory.CreateTempSubdirectory("CanIDelete-Soporte-").FullName;
        string p(string name) => Path.Combine(dir, name);
        void Put(string name, string text) => File.WriteAllText(p(name), text);
        void Zip(string file, string entry, string xml)
        {
            using var zip = ZipFile.Open(p(file), ZipArchiveMode.Create);
            using var sw = new StreamWriter(zip.CreateEntry(entry).Open());
            sw.Write(xml);
        }
        Directory.CreateDirectory(p("art"));
        Directory.CreateDirectory(p("scenes"));
        const string asset = "art/mi foto.png";
        string uri = new Uri(p(asset)).AbsoluteUri;
        Put(asset, "original");
        Put("list.m3u", "#EXTM3U\nart/mi foto.png\nhttps://example.org/track.ogg\n//red/track.ogg");
        Put("list.m3u8", "#EXTINF:01\n./art/mi foto.png\nart/mi foto.png");
        Put("list.pls", "[playlist]\nFile1=art/mi foto.png\nTitle1=sin enlace\nNumberOfEntries=1");
        Put("list.wpl", "<smil><body><seq><media src='art/mi foto.png'/></seq></body></smil>");
        Put("list.xspf", "<playlist><trackList><track><location>art/mi%20foto.png</location></track></trackList></playlist>");
        Put("edit.kdenlive", "<mlt><producer><property name='resource'>art/mi foto.png</property></producer><producer><property name='resource'>blue</property><property name='mlt_service'>color</property></producer></mlt>");
        Put("edit.mlt", "<mlt><chain><property name='resource'>2:art/mi foto.png</property><property name='mlt_service'>timewarp</property></chain></mlt>");
        Put("edit.osp", """{"files":[{"path":"art/mi foto.png"}]}""");
        Put("edit.rpp", "  FILE \"art/mi foto.png\" 0");
        Put("edit.obj", "mtllib library.mtl");
        Put("library.mtl", "map_Kd -s 1 1 1 art/mi foto.png");
        Put("project.godot", "");
        Put("scenes/main.tscn", "[ext_resource type=\"Texture2D\" path=\"res://art/mi foto.png\" id=\"1\"]");
        Put("scenes/t.tres", "[ext_resource path=\"res://art/mi foto.png\"]");
        Put("scenes/test.gd", "# load('absent.png')\nvar t = preload('res://art/mi foto.png') # load('false.ogg')\nvar u = load(name)");
        const string json = """{"asset":{"version":"2.0"},"images":[{"uri":"art/mi%20foto.png#0"},{"uri":"data:image/png;base64,abc"},{"uri":"https://example.org/test.png"}]}""";
        Put("model.gltf", json);
        using (var b = new BinaryWriter(File.Create(p("model.glb"))))
        {
            byte[] data = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) & ~3));
            b.Write(0x46546C67); b.Write(2); b.Write(20 + data.Length);
            b.Write(data.Length); b.Write(0x4E4F534A); b.Write(data);
        }
        Put("bad.glb", "bad");
        Put("blocked.wpl", "<!DOCTYPE smil [<!ENTITY x 'ignored'>]><smil/>");
        Put("bad.osp", "{");
        Zip("doc.odt", "content.xml", $"<doc xmlns:xlink='http://www.w3.org/1999/xlink'><img xlink:href='{uri}'/><img xlink:href='Pictures/embedded.png'/></doc>");
        Zip("file.xlsm", "_rels/.rels", "<Relationships><Relationship TargetMode='External' Target='art/mi%20foto.png'/><Relationship Target='inside'/></Relationships>");
        Put("asset.url", "[InternetShortcut]\nURL=" + uri);
        Put("index.html", "<video poster='art/mi%20foto.png'></video><object data='./art/mi%20foto.png'></object>");
        Put("more.css", "@import 'site.css';");
        Put("site.css", "");
        Put("app.webmanifest", """{"icons":[{"src":"./art/mi%20foto.png"}]}""");
        Put("a.js", "import a from './art/mi%20foto.png'; import x from 'other'; /* require('./missing.png') */");
        Put("b.ts", "const a = new URL('./art/mi%20foto.png', import.meta.url); require('./dir/' + val);");
        Put("c.jsx", "export {a} from './art/mi%20foto.png'; // import './missing.js'");
        Put("d.mjs", "import('./art/mi%20foto.png'); import('./' + value);");
        Put("e.cjs", "require('./art/mi%20foto.png'); const x = \"require('./missing.js')\";");
        var cache = new ScanCache();
        Report Scan(string file) => Scanner.Run(p(file), dir, default, null, cache);
        var r = Scan(asset);
        bool All(params string[] names) => names.All(n => r.Matches.Any(m => Path.GetFileName(m.Source) == n));
        check(All("list.m3u", "list.m3u8", "list.pls", "list.wpl", "list.xspf"), "cinco formatos de listas de reproducción");
        check(All("edit.mlt", "edit.kdenlive", "edit.osp", "edit.rpp"), "Kdenlive, MLT, OpenShot y REAPER");
        check(All("model.glb", "model.gltf", "library.mtl") && Scan("library.mtl").SourceCount == 1, "glTF, GLB, OBJ y opciones de texturas MTL");
        check(All("main.tscn", "t.tres", "test.gd"), "Godot resuelve res:// desde subcarpetas");
        check(All("doc.odt", "file.xlsm", "asset.url", "index.html"), "OpenDocument, archivo con macros, acceso URL y póster HTML");
        check(All("app.webmanifest","a.js","b.ts","c.jsx","d.mjs","e.cjs"), "recursos estáticos de manifiesto, JavaScript y TypeScript");
        check(Scan("site.css").SourceCount == 1, "importación CSS entre comillas");
        check(r.Broken.Count == 0 && r.Matches.Count == 25 && r.SourceCount == 25, "se ignoran paquetes, comentarios, rutas dinámicas, objetos incrustados, generadores y recursos remotos de las muestras");
        check(r.Failed == 3 && r.Warnings.Count == 3, "GLB truncado, DTD y JSON inválido quedan en avisos");
        check(r.Coverage.Values.Sum(i => i.Total) == Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length &&
              r.Coverage[".wpl"].Failed == 1 && r.Coverage[".wpl"].Partial == 1, "cobertura cuadrada por extensión y estado");
        Put("art/otros.txt", "");
        Put("art/local.md", "[a](mi%20foto.png)");
        var folder = Scan("art");
        var rename = folder.SimulateRename("new-art");
        check(rename.Count(m => m.AtRisk) == 25 && rename.Count(m => !m.AtRisk) == 1 && !Directory.Exists(p("new-art")),
              "renombrar una carpeta conserva la referencia interna relativa sin tocar el disco");
        foreach (string bad in new[] { "CON", "x.", "art", "scenes", "../otro", "a:b" })
        {
            try { folder.SimulateRename(bad); throw new Exception("Nombre aceptado " + bad); }
            catch (IOException) { }
        }
        check(true, "rechazo de nombres reservados, rutas y colisiones");
        check(folder.Contents.Count == 3 && folder.Contents[0].Title == "mi foto.png" && folder.Contents[0].Detail.Contains("25 desde fuera") &&
              folder.Contents[0].Detail.Contains("1 internos"), "impacto por archivo y separación de enlaces externos e internos");
        check(Scan("scenes").Outgoing.Count == 3 && Scan("scenes").Simulate(p("art")).All(i => !i.AtRisk), "mover escenas dentro del proyecto mantiene los enlaces res://");
        var other = Directory.CreateTempSubdirectory("CanIDelete-Move-").FullName;
        check(Scan("scenes").Simulate(other).Count(i => i.AtRisk) == 3, "mover escenas fuera del proyecto alerta de la pérdida de enlaces");
        File.Delete(p("project.godot"));
        var again = Scan(asset);
        check(again.Reused > 0 && again.Warnings.Count == 6 && again.SourceCount == 23, "la caché vuelve a buscar la raíz de Godot en cada pasada");
        Put("root.md", "[page](index.html) [alt](a.js) [cycle](top.md)");
        Put("top.md", "[doc](root.md)");
        Put("cycle.md", "[self](cycle.md)");
        var chain = Scan(asset);
        check(chain.Indirect.Count == 3 && chain.Indirect.Any(m => m.Source == p("edit.obj") && m.Via == p("library.mtl") && m.Depth == 2) &&
               chain.Indirect.Any(m => m.Source == p("top.md") && m.Depth == 3) &&
              chain.Indirect.Any(m => m.Source == p("root.md") && m.Depth == 2), "rutas indirectas más cortas sin duplicados ni ciclos");
        check(chain.Simulate(null).Count == chain.Matches.Count, "el efecto indirecto no se contabiliza como pérdida directa");
        chain.Warnings.Add(new(p("a.js"), "", "<script>mensaje de prueba</script>"));
        ReportWriter.Save(p("report.html"), dir, chain, null, chain.Simulate(null));
        string html = File.ReadAllText(p("report.html"));
        check(html.Contains("&lt;script&gt;") && !html.Contains("<script>") && html.Contains("Indirectos") && html.Contains("Simulación"),
              "el informe HTML escapa los datos e incluye el impacto");
        try { ReportWriter.Save(p("report.html"), dir, chain, null, null); throw new Exception("Sobrescritura de informe"); }
        catch (IOException) { check(File.ReadAllText(p("report.html")) == html, "un informe existente no se sobrescribe"); }
        ReportWriter.Save(p("report.json"), dir, chain, null, null);
        using var jsonReport = System.Text.Json.JsonDocument.Parse(File.ReadAllText(p("report.json")));
        check(jsonReport.RootElement.GetProperty("report").GetProperty("Indirect").GetArrayLength() == 3 &&
             !jsonReport.RootElement.GetProperty("report").GetProperty("Edges")[0].TryGetProperty("Raw", out _),
             "informe JSON con dependencias indirectas sin rutas en bruto del lector");
        check(File.ReadAllText(p(asset)) == "original", "archivo de prueba sin modificar");
    }
}
