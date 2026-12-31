using System.IO;
using System.IO.Compression;
using System.Text;
using CanIDelete;

static class FormatsTest
{
    static byte[] N(int i, int bytes = 4) => BitConverter.GetBytes((long)i).Reverse().TakeLast(bytes).ToArray();
    static byte[] A(string s) => Encoding.ASCII.GetBytes(s);
    static byte[] Pack(byte[] b, int n = 4) => [.. N(b.Length, n), .. b];
    // Minimal containers with a resource record and/or linked descriptor.
    static byte[] Psd(bool psb, string target)
    {
        int n = psb ? 8 : 4;
        var xml = A($"<data xmlns:stRef='http://ns.adobe.com/xap/1.0/sType/ResourceRef#' stRef:filePath='{target}'/>");
        byte[] resource = [.. A("8BIM"), .. N(1060, 2), 0, 0, .. Pack(xml), .. new byte[xml.Length % 2]];
        byte[] desc = [.. A("liFE"), .. N(8), .. A("fullPathTEXT"), .. N(target.Length), .. Encoding.BigEndianUnicode.GetBytes(target)];
        byte[] layer = [.. N(0, n), .. N(0), .. A("8BIMlnkE"), .. Pack(desc), .. new byte[(4 - desc.Length % 4) % 4]];
        return [.. A("8BPS"), .. N(psb ? 2 : 1, 2), .. new byte[20], .. N(0), .. Pack(psb ? resource : []), .. Pack(psb ? [] : layer, n)];
    }
    public static void Run(Action<bool, string> check)
    {
        var dir = Directory.CreateTempSubdirectory("CanIDelete-Formats-").FullName;
        string p(string name) => Path.Combine(dir, name);
        const string target = "arte.png";
        File.WriteAllText(p(target), "demo");
        File.WriteAllBytes(p("imagen.psd"), Psd(false, target));
        File.WriteAllBytes(p("cartel.psb"), Psd(true, target));
        const string xml = "<PremiereData><Media><FilePath>arte.png</FilePath><RelativePath>./arte.png</RelativePath></Media></PremiereData>";
        File.WriteAllText(p("a.prproj"), xml);
        using (var gzip = new GZipStream(File.Create(p("b.prproj")), CompressionLevel.Optimal)) gzip.Write(A(xml));
        File.WriteAllText(p("invalido.prproj"), "<!DOCTYPE t><t/>");
        File.WriteAllText(p("invalido.psd"), "error");
        File.WriteAllText(p("invalido.blend"), "error");
        File.WriteAllText(p("no.md"), "[no](https://example.org/arte.png) [red](file://server/share/arte.png) [falta](fantasma.png)");
        var r = Scanner.Run(p(target), dir, default);
        foreach (var i in r.Warnings) Console.WriteLine(i.Detail);
        check(r.Matches.Count == 4 && r.Partial == 4, "Premiere XML y gzip, PSD lnkE, PSB XMP");
        check(r.Warnings.Count == 3, "DTD y proyectos dañados");
        check(r.Broken.Count == 1 && r.Broken[0].Destination == p("fantasma.png"), "enlace local roto, omisión de red y URL");
        var folder = Directory.CreateDirectory(p("colección")).FullName;
        File.WriteAllText(p(@"colección\copia.md"), "[foto](f.png) [externo](../arte.png)");
        File.WriteAllText(p(@"colección\f.png"), "imagen");
        File.WriteAllText(p("fuera.md"), "[local](colección/f.png)");
        var destination = Directory.CreateDirectory(p("traslado")).FullName;
        var folderReport = Scanner.Run(folder, dir, default);
        var moves = folderReport.Simulate(destination);
        check(moves.Count == 3 && moves.Count(i => i.AtRisk) == 2 && moves.Single(i => !i.AtRisk).After == p(@"traslado\colección\f.png"), "traslado, referencias entrantes, salientes e internas");
        check(folderReport.Simulate(null).Count == 1, "eliminación virtual de carpeta");
        check(!Path.Exists(p(@"traslado\colección")) && File.Exists(p(@"colección\f.png")), "simulación sin escrituras");
        try { folderReport.Simulate(folder); throw new Exception("destino inválido permitido"); }
        catch (IOException) { check(true, "destino inválido rechazado"); }
        File.AppendAllText(p(@"colección\copia.md"), " [absoluta](" + new Uri(p(@"colección\f.png")).AbsoluteUri + ")");
        var mixed = Scanner.Run(folder, dir, default).Simulate(destination);
        check(mixed.Count == 3 && mixed.All(i => i.AtRisk), "misma pareja de archivos con rutas absoluta y relativa");
        var blender = Path.GetFullPath("obj/blendtest");
        if (Directory.Exists(blender))
        {
            var blends = Scanner.Run(Path.Combine(blender, "foto.png"), blender, default);
            foreach (var error in blends.Warnings) Console.WriteLine(error);
            check(blends.Matches.Count == 2, "Blender 5.3 real y comprimido Zstandard");
        }
    }
}
