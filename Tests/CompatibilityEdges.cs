using System.IO;
using System.Text;
using CanIDelete;

static class CompatibilityEdges
{
    public static void Run(Action<bool,string> check)
    {
        string root=Directory.CreateTempSubdirectory("CanIDelete-Extra-").FullName;
        string p(string name) => Path.Combine(root,name);
        string target = p("foto.png");
        File.WriteAllText(target,"demo");
        void Write(string name,string value) => File.WriteAllText(p(name),value);
        Write("project.mine","{\"image\":\"foto.png\",\"unused\":\"other.png\"}");
        var cache = new ScanCache();
        var profiles = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) { [".mine"] = ".json" };
        Report Scan() => Scanner.Run(target,root,default,null,cache,profiles);
        var report = Scan();
        check(report.SourceCount == 1 && report.Coverage[".mine"].Detail.Contains("JSON"),"extensión manual como JSON");
        profiles[".mine"]=".css";
        check(Scan().SourceCount == 0, "cambiar lector de una extensión invalida la caché");
        profiles.Clear();
        check(Scan().Coverage[".mine"].Skipped == 1, "eliminar una regla restablece la cobertura");
        check(!ReaderProfiles.Allowed(".docx") && !ReaderProfiles.Allowed("../ruta") && !ReaderProfiles.Allowed(".abc/.def")
             && ReaderProfiles.Allowed(".mi-lector"),"no se permiten reglas sobre lectores integrados ni rutas");
        string folder=Directory.CreateTempSubdirectory("CanIDelete-Profiles-").FullName;
        string file=Path.Combine(folder,"profiles.json");
        ReaderProfiles.Save(file,new() {[".custom"]=".xml",[".ppt"]=".html",[".bad"]="powershell",[".nueva"]=".md"});
        var loaded=ReaderProfiles.Load(file);
        check(loaded.Count == 2 && loaded[".CUSTOM"] == ".xml","persistencia limitada a lectores conocidos y extensiones nuevas");
        Write("demo.html","<style>.a{background:url('foto.png')}</style><picture><source srcset=\"data:image/png;base64,xxxx 1x, foto.png 2x\"></picture>");
        Write("otro.html","<img srcset=\"foto.png 1x, https://example.org/skip.jpg 2x\"><span style=\"background:url(foto.png)\"></span>");
        Write("ejemplo.html","<script>var x = '<img srcset=\"no.jpg 1x\">'</script><!-- <img src='skip.jpg'> -->");
        Write("invalid.fbx","Kaydara FBX Binary  \0\x1a\0bad");
        Write("skip.cmd","rem call missing.bat\r\ncall %TEMP%\\missing.bat");
        Write("skip.iss","[Files]\nSource: \"*.dll\"; DestDir: \"{app}\"");
        Write("skip.gradle","// apply from: 'missing.gradle'\napply from: \"$var/file.gradle\"");
        Write("skip.texi","@c @include missing.texi");
        Write("skip.x3d","<X3D><ImageTexture url='https://example.org/other.png'/></X3D>");
        Write("skip.urdf","<robot><mesh filename='package://x/file.stl'/></robot>");
        Write("skip.lua","-- io.open('other.png')");
        Write("skip.nim","# staticRead(\"other.png\")");
        Write("skip.doc","HYPERLINK \"other.png\"");
        Write("skip.dae","<!DOCTYPE a [<!ENTITY e SYSTEM \"file:///do-not-load\">]><image><init_from>&e;</init_from></image>");
        Write("skip.unity","%YAML 1.1\nmaterial: {fileID: 2100000, guid: 0000000000000000f000000000000000, type: 0}");
        Write("skip.asset","this is not Unity");
        Write("skip.typ","// #image(\"missing.jpg\")");
        Write("skip.asm","; incbin \"missing.jpg\"");
        report=Scan();
        check(report.Matches.Count==2 && report.Broken.Count==0,"srcset, CSS incrustado y exclusión de datos, variables, comentarios y URL");
        check(report.Warnings.Count==4 && report.Failed==4,"archivo ajeno, entidad XML, FBX truncado y documento OLE inválido producen avisos");
        Write("needs.html","<img srcset=\"old.png 1x, other.png 2x\"><i style=\"background:url(old.png)\"></i>");
        var repair=RepairPlan.Preview(p("needs.html"),p("old.png"),target);
        repair.SaveCopy();
        check(repair.Count==2 && File.ReadAllText(repair.CopyPath).Contains("foto.png 1x, other.png 2x"),"reparación selectiva de srcset y estilos sin alterar descriptores");
        foreach (bool wide in new[]{false,true})
        {
            string filename=p(wide?"nuevo.fbx":"viejo.fbx");
            BinaryFbx(filename,wide);
            var binary = Scan();
            check(binary.Edges.Count(e => e.Source == filename) == 1 && binary.Edges.Any(e => e.Source == filename && e.Destination==target),
                $"FBX {(wide ? 7500 : 7400)} con imagen externa e incrustada");
        }
        if (Directory.Exists("obj/FormatSamples08") && Directory.GetFiles("obj/FormatSamples08").Length == 11)
        {
            string dir=Path.GetFullPath("obj/FormatSamples08");
            var actual=Scanner.Run(dir,dir,default);
            check(actual.Parsed==11 && actual.Failed==0 && actual.Warnings.Count==0,"seis documentos binarios Apache POI y cinco modelos Assimp leídos");
            check(actual.Edges.Select(e=>Path.GetFileName(e.Destination)).ToHashSet().SetEquals(["duckCM.tga","EarthCylindric.jpg"])
                && actual.Edges.Count==2,"solo texturas externas de COLLADA, sin falsas rutas de FBX incrustado");
        }
    }

    static void BinaryFbx(string file,bool wide)
    {
        using var stream=File.Open(file,FileMode.CreateNew);
        using var writer=new BinaryWriter(stream);
        writer.Write("Kaydara FBX Binary  \0\x1a\0"u8);
        writer.Write(wide?7500:7400);
        void Size(long n) { if (wide) writer.Write(n); else writer.Write((uint)n); }
        void Node(string name,Action body=null,string prop=null)
        {
            long position=stream.Position;
            Size(0); Size(prop==null?0:1); Size(prop==null?0:5+prop.Length);
            writer.Write((byte)name.Length);writer.Write(Encoding.ASCII.GetBytes(name));
            if (prop!=null) { writer.Write((byte)(name=="Content"?'R':'S')); writer.Write(prop.Length); writer.Write(Encoding.UTF8.GetBytes(prop)); }
            if (body!=null) { body(); writer.Write(new byte[wide?25:13]); }
            long end=stream.Position;
            stream.Position=position; Size(end); stream.Position=end;
        }
        Node("Objects",() =>
        {
            Node("Texture",()=> { Node("FileName",prop:"other.png"); Node("RelativeFilename",prop:"foto.png"); });
            Node("Video",()=> { Node("RelativeFilename",prop:"inside.png"); Node("Content",prop:"packed"); });
            Node("Texture",()=>Node("RelativeFilename",prop:"inside.png"));
        });
        writer.Write(new byte[wide?25:13]);
    }
}
