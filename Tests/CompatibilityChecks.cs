using System.IO;
using System.IO.Compression;
using System.Text;
using CanIDelete;

internal static class CompatibilityChecks
{
    const string Asset = "art/asset.png";
    const string GuidA = "36f60044e0db4176a3a1c3de9700cabc";
    const string Meta = "fileFormatVersion: 2\nguid: " + GuidA + "\n";
    const string UnityRef = "  m_Texture: {fileID: 2800000, guid: " + GuidA + ", type: 3}\n";

    static string Sample(string ext,string family)
    {
        if (family == "model") return ModelSamples.Data[ext];
        if (family == "unity")
            return ext == ".meta" ? "fileFormatVersion: 2\nguid: 12345678123456781234567812345678\nTextureImporter:\n"+UnityRef :
                "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!21 &2100000\nMaterial:\n"+UnityRef;
        if (family == "flat") return "<office xmlns:xlink='http://www.w3.org/1999/xlink'><image xlink:href='art/asset.png'/></office>";
        if (family == "html") return "<section><img src='art/asset.png'><img src='{{unresolved}}'/></section>";
        if (family == "md") return "![image](art/asset.png)";
        if (family == "css") return ".image { background-image: url('art/asset.png'); }";
        if (family == "js") return "export { art } from './art/asset.png';";
        if (family == "include") return "#include \"art/asset.png\"\n#include <ignore.h>";
        if (family == "tex") return "\\includegraphics{art/asset.png}";
        if (family == "xml") return ext switch
        {
            ".vcproj" => "<VisualStudioProject><Files><File RelativePath='art/asset.png'/></Files></VisualStudioProject>",
            ".wxs" or ".wxi" => "<Wix><File Source='art/asset.png'/></Wix>",
            ".appxmanifest" => "<Package><Properties><Logo>art/asset.png</Logo></Properties></Package>",
            ".appinstaller" => "<AppInstaller><MainPackage Uri='art/asset.png'/></AppInstaller>",
            ".application" or ".vsto" => "<assembly><dependentAssembly codebase='art/asset.png'/></assembly>",
            ".cbp" => "<CodeBlocks_project_file><Project><Unit filename='art/asset.png'/></Project></CodeBlocks_project_file>",
            ".workspace" => "<CodeBlocks_workspace_file><Workspace><Project filename='art/asset.png'/></Workspace></CodeBlocks_workspace_file>",
            ".cproject" => "<cproject><storageModule><entry kind='includeFile' name='art/asset.png'/></storageModule></cproject>",
            ".project" => "<projectDescription><linkedResources><link><location>art/asset.png</location></link></linkedResources></projectDescription>",
            ".uvproj" or ".uvprojx" => "<Project><File><FilePath>art/asset.png</FilePath></File></Project>",
            ".ewp" => "<project><file><name>art/asset.png</name></file></project>",
            ".eww" => "<workspace><project><path>art/asset.png</path></project></workspace>",
            ".lpi" or ".lpk" => "<CONFIG><Unit0><Filename Value='art/asset.png'/></Unit0></CONFIG>",
            ".xpr" => "<Project><File Path='art/asset.png'/></Project>",
            ".fo" or ".xslfo" => "<root><external-graphic src='art/asset.png'/></root>",
            ".wsdl" => "<definitions><import location='art/asset.png'/></definitions>",
            ".vsixmanifest" => "<PackageManifest><Assets><Asset Path='art/asset.png'/></Assets></PackageManifest>",
            ".xlf" or ".xliff" => "<xliff><file><external-file href='art/asset.png'/></file></xliff>",
            ".dbk" or ".docbook" => "<book><imagedata fileref='art/asset.png'/></book>",
            ".tei" => "<TEI><graphic url='art/asset.png'/></TEI>",
            ".nxml" => "<article xmlns:xlink='http://www.w3.org/1999/xlink'><graphic xlink:href='art/asset.png'/></article>",
            ".xbl" or ".xul" => "<window><image src='art/asset.png'/></window>",
            ".xamlx" => "<Activity><Image Source='art/asset.png'/></Activity>",
            ".xpl" or ".xproc" or ".rng" or ".sch" or ".dita" or ".ditamap" => "<root><include href='art/asset.png'/></root>",
            _ => "<Project><ItemGroup><Content Include='art/asset.png'/><PackageReference Include='Ignore.Package'/></ItemGroup></Project>"
        };
        return ext switch
        {
            ".rest" => ".. image:: art/asset.png",
            ".asc" => "image::art/asset.png[]",
            ".pyi" or ".pyx" or ".pxi" or ".sage" or ".ipy" => "img = open('art/asset.png')",
            ".rake" or ".gemspec" or ".ru" or ".podspec" or ".rbw" or ".builder" => "File.read('art/asset.png')",
            ".luau" or ".rockspec" => "io.open('art/asset.png')",
            ".rprofile" => "source('art/asset.png')",
            ".ksh" or ".bashrc" or ".zshrc" or ".profile" or ".bash_profile" or ".zprofile" or ".command" => "source 'art/asset.png'",
            ".dae" => "<COLLADA><library_images><image><init_from>art/asset.png</init_from></image></library_images></COLLADA>",
            ".x3d" => "<X3D><Scene><ImageTexture url='\"art/asset.png\" \"https://invalid.example/skip.png\"'/></Scene></X3D>",
            ".urdf" or ".xacro" => "<robot><material><texture filename='art/asset.png'/></material></robot>",
            ".mjcf" => "<mujoco><asset><texture file='art/asset.png'/></asset></mujoco>",
            ".sdf" or ".world" => "<sdf><mesh><uri>art/asset.png</uri></mesh></sdf>",
            ".tx" => "<template><tileset source='art/asset.png'/></template>",
            ".tps" => "<data><array><filename>art/asset.png</filename></array></data>",
            ".plist" => "<plist><dict><key>textureFileName</key><string>art/asset.png</string></dict></plist>",
            ".scml" => "<spriter_data><folder><file name='art/asset.png'/></folder></spriter_data>",
            ".scon" => """{"folder":[{"file":[{"name":"art/asset.png"}]}]}""",
            ".yy" or ".yyp" => """{"resources":[{"id":{"name":"logo","path":"art/asset.png"}}]}""",
            ".gmx" => "<sprite><frames><frame>art/asset.png</frame></frames></sprite>",
            ".pex" => "<particleEmitterConfig><texture name='art/asset.png'/></particleEmitterConfig>",
            ".sif" or ".sifz" => "<canvas><layer type='import'><param name='filename'><string>art/asset.png</string></param></layer></canvas>",
            ".melt" => "<mlt><producer><property name='resource'>art/asset.png</property></producer></mlt>",
            ".xges" => "<ges><project><asset extractable-type-name='GESUriClip' id='art/asset.png'/></project></ges>",
            ".mpd" => "<MPD><SegmentList><SegmentURL media='art/asset.png'/></SegmentList></MPD>",
            ".ismc" => "<SmoothStreamingMedia><StreamIndex Url='art/asset.png'/></SmoothStreamingMedia>",
            ".ism" or ".smil2" or ".sml" => "<smil><body><video src='art/asset.png'/></body></smil>",
            ".ttml" or ".dfxp" => "<tt><body><image src='art/asset.png'/></body></tt>",
            ".zpl" => "<smil><body><seq><media src='art/asset.png'/></seq></body></smil>",
            ".wmx" => "<ASX><ENTRY><REF HREF='art/asset.png'/></ENTRY></ASX>",
            ".mmpz" => "<multimedia-project><sampleclip src='art/asset.png'/></multimedia-project>",
            ".h2song" => "<song><instrument><layer><filename>art/asset.png</filename></layer></instrument></song>",
            ".h2playlist" => "<playlist><Songs><next><song>art/asset.png</song></next></Songs></playlist>",
            ".ardour.bak" => "<Session><Sources><Source name='art/asset.png'/></Sources></Session>",
            ".code-workspace" => """{"launch":{"configurations":[{"program":"art/asset.png"}]}}""",
            ".sublime-project" or ".sublime-workspace" => """{"buffers":[{"file":"art/asset.png"}]}""",
            ".slnf" => """{"solution":{"path":"art/asset.png"}}""",
            ".xcworkspacedata" => "<Workspace><FileRef location='group:art/asset.png'/></Workspace>",
            _ => LiteralSamples.Example(ext)
        };
    }

    static void Make(string path,string ext,string family,string target)
    {
        if (family == "ole") { OfficeFixture.Make(path,ext,Asset); return; }
        if (family is "office" or "odf")
        {
            using var zip = ZipFile.Open(path,ZipArchiveMode.Create);
            using var writer = new StreamWriter(zip.CreateEntry(family == "odf" ? "content.xml" : "_rels/.rels").Open());
            writer.Write(family == "odf" ?
                $"<root xmlns:xlink='http://www.w3.org/1999/xlink'><img xlink:href='{new Uri(target).AbsoluteUri}'/></root>" :
                "<Relationships><Relationship TargetMode='External' Target='art/asset.png'/><Relationship Target='skip.png'/></Relationships>");
            return;
        }
        string sample = Sample(ext,family);
        if (ext is ".sifz" or ".mmpz")
        {
            using var file = File.Create(path);
            using Stream compressed = ext == ".sifz" ? new GZipStream(file,CompressionLevel.Fastest) : new ZLibStream(file,CompressionLevel.Fastest);
            compressed.Write(Encoding.UTF8.GetBytes(sample));
        }
        else File.WriteAllText(path,sample);
    }
    public static void Run(Action<bool,string> check)
    {
        string root = Directory.CreateTempSubdirectory("CanIDelete-Ext-").FullName;
        string p(string name) => Path.GetFullPath(Path.Combine(root,name));
        Directory.CreateDirectory(p("art"));
        var target = p(Asset);
        File.WriteAllText(target,"asset");
        File.WriteAllText(target+".meta",Meta);
        var cases = new Dictionary<string,string>();
        foreach (string ext in FormatCatalog.Extensions)
        {
            if (ExtendedCatalog.Family(ext) is not string family) continue;
            string source = p("demo" + ext);
            Make(source,ext,family,target);
            cases.Add(source,ext);
        }
        foreach (var (name,mode) in ExtendedCatalog.Names)
        {
            File.WriteAllText(p(name),mode switch
            {
                ".cmake" => "include(\"art/asset.png\")",
                ".rb" => "File.read('art/asset.png')",
                _ => LiteralSamples.Example(mode)
            });
            cases.Add(p(name),name);
        }
        File.WriteAllText(p("tiles.tsx"),"<?xml version='1.0'?><tileset><image source='art/asset.png'/></tileset>");
        cases.Add(p("tiles.tsx"),"Tiled TSX");
        var cache = new ScanCache();
        var report = Scanner.Run(target,root,default,null,cache);
        var matches = report.Matches.Select(x => x.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (file,ext) in cases)
            if (!matches.Contains(file)) Console.WriteLine($"MISSING {ext}");
        foreach (var w in report.Warnings.Take(15)) Console.WriteLine($"WARNING {Path.GetFileName(w.Source)} {w.Detail}");
        foreach (var w in report.Broken.Take(15)) Console.WriteLine($"BROKEN {Path.GetFileName(w.Source)} {Path.GetFileName(w.Destination)}");
        foreach (var (file,ext) in cases) check(matches.Contains(file),"referencia verificada en " + ext);
        check(report.Broken.Count == 0 && report.Warnings.Count == 0 && report.SourceCount == cases.Count,"formatos ampliados sin destinos espurios");
        check(report.SimulateRename("foto.png").Any(i => i.AtRisk && i.Source.EndsWith(".prefab")), "avisar si un recurso Unity se separa de su .meta");
        var plan = PackPlan.Build(report,[p("demo.prefab")]);
        check(plan.Items.Any(i => i.File.Path == target + ".meta") && plan.Items.Any(i => i.File.Path == target),"ZIP Unity con recurso y su identidad");
        File.Move(target,p("art/movido.png"));
        File.Move(target+".meta",p("art/movido.png.meta"));
        var moved = Scanner.Run(p("art/movido.png"),root,default,null,cache);
        check(moved.Reused > 0 && moved.Matches.Any(m => m.Source.EndsWith(".unity")),"Unity conserva el GUID con caché al mover recurso y metadatos");
        File.WriteAllText(p("otro.png.meta"),Meta);
        var duplicate = Scanner.Run(p("art/movido.png"),root,default,null,cache);
        check(duplicate.Warnings.Any(w => w.Source.EndsWith(".prefab")) && duplicate.Matches.Count==0,"GUID ambiguo produce aviso sin inventar destino");
    }
}
