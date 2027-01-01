using System.IO;
using System.IO.Compression;
using CanIDelete;

static class CatalogChecks
{
    public static void Run(Action<bool, string> check)
    {
        string dir = Directory.CreateTempSubdirectory("CanIDelete-Catalog-").FullName;
        string p(string name) => Path.Combine(dir, name);
        string source(string ext) => p("demo" + ext);
        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Directory.CreateDirectory(p("art"));
        string target = p(@"art\asset.png");
        File.WriteAllText(target, "asset");
        string uri = new Uri(target).AbsoluteUri;
        File.WriteAllText(p("project.godot"), "[application]");
        void Add(string ext, string content)
        {
            File.WriteAllText(source(ext), content);
            expected.Add(ext);
        }
        void Zip(string ext, string entry, string xml)
        {
            using var zip = ZipFile.Open(source(ext), ZipArchiveMode.Create);
            using var writer = new StreamWriter(zip.CreateEntry(entry).Open());
            writer.Write(xml);
            expected.Add(ext);
        }
        void Gzip(string ext, string xml)
        {
            using var gzip = new GZipStream(File.Create(source(ext)), CompressionLevel.Fastest);
            using var writer = new StreamWriter(gzip);
            writer.Write(xml);
            expected.Add(ext);
        }

        foreach (var ext in FormatCatalog.Extensions)
        {
            if (ExtendedCatalog.Family(ext) != null) continue;
            switch (ext)
            {
                case ".pdf":
                    PdfFixture.Create(source(ext));
                    expected.Add(ext); break;
                case ".rtf": Add(ext, "{\\rtf1{\\field{\\*\\fldinst HYPERLINK \"art/asset.png\"}}}"); break;
                case ".qgs" or ".qlr": Add(ext, "<qgis><datasource>./art/asset.png|layername=xyz</datasource><datasource>dbname='fake' table='skip'</datasource></qgis>"); break;
                case ".qgz": Zip(ext, "map.qgs", "<qgis><datasource>art/asset.png</datasource></qgis>"); break;
                case ".kml": Add(ext, "<kml><Icon><href>art/asset.png</href></Icon></kml>"); break;
                case ".gml": Add(ext, "<root xmlns:xlink='http://www.w3.org/1999/xlink'><item xlink:href='art/asset.png#A'/></root>"); break;
                case ".gpx": Add(ext, "<gpx><link href='art/asset.png'/></gpx>"); break;
                case ".vrt": Add(ext, "<VRTDataset><SourceFilename relativeToVRT='1'>art/asset.png</SourceFilename></VRTDataset>"); break;
                case ".tmx": Add(ext, "<map><image source='art/asset.png'/></map>"); break;
                case ".tmj" or ".tsj": Add(ext, """{"layers":[{"image":"art/asset.png"}]}"""); break;
                case ".aepx": Add(ext, "<Project><fileReference fullpath='art/asset.png'/></Project>"); break;
                case ".fcpxml": Add(ext, $"<!DOCTYPE fcpxml><fcpxml><asset><media-rep src='{uri}'/></asset></fcpxml>"); break;
                case ".xmeml": Add(ext, $"<xmeml><pathurl>{uri}</pathurl></xmeml>"); break;
                case ".otio": Add(ext, """{"OTIO_SCHEMA":"ExternalReference.1","target_url":"art/asset.png"}"""); break;
                case ".edl": Add(ext, "* SOURCE FILE: art/asset.png"); break;
                case ".ma": Add(ext, "setAttr \".ftn\" -type \"string\" \"art/asset.png\";"); break;
                case ".usda": Add(ext, "#usda 1.0\nasset inputs:file = @art/asset.png@"); break;
                case ".atlas": Add(ext, "art/asset.png\nsize: 123,123"); break;
                case ".fnt": Add(ext, "page id=0 file=\"art/asset.png\""); break;
                case ".java" or ".kt" or ".kts": Add(ext, "File(\"art/asset.png\")"); break;
                case ".cs" or ".csx" or ".fs" or ".fsx" or ".vb":
                    Add(ext, "File.ReadAllBytes(\"art/asset.png\")"); break;
                case ".vbs": Add(ext, "fso.OpenTextFile(\"art/asset.png\", 1)"); break;
                case ".ps1" or ".psm1" or ".psd1":
                    Add(ext, "Get-Content \"$PSScriptRoot/art/asset.png\""); break;
                case ".go": Add(ext, "//go:embed art/asset.png"); break;
                case ".rs": Add(ext, "include_bytes!(\"art/asset.png\")"); break;
                case ".zig": Add(ext, "@embedFile(\"art/asset.png\")"); break;
                case ".dart": Add(ext, "import 'art/asset.png';"); break;
                case ".hh" or ".c" or ".cc" or ".cpp" or ".cxx" or ".h" or ".hpp" or ".hxx" or ".inl" or ".ino" or ".cu" or ".cuh"
                    or ".glsl" or ".hlsl" or ".hlsli" or ".vert" or ".frag" or ".shader":
                    Add(ext, "#include \"art/asset.png\"\n#include <stdio.h>\n// #include \"absent.png\""); break;
                case ".py" or ".pyw": Add(ext, "with open('art/asset.png', 'rb') as f:\n    pass\n# open('absent.png')\nopen(f'{var}/unknown.png')"); break;
                case ".lua": Add(ext, "local t = love.graphics.newImage('art/asset.png')"); break;
                case ".rb": Add(ext, "File.read('art/asset.png')"); break;
                case ".r": Add(ext, "x <- read.csv('art/asset.png')"); break;
                case ".sh" or ".bash" or ".zsh": Add(ext, "source ./art/asset.png\nsource $ROOT/missing.sh"); break;
                case ".godot" or ".import": Add(ext, "source_file=\"res://art/asset.png\""); break;
                case ".gdshader" or ".gdshaderinc": Add(ext, "#include \"res://art/asset.png\""); break;
                case ".sfz": Add(ext, "<region> sample=art/asset.png key=12"); break;
                case ".mmp": Add(ext, "<song><sampleclip src='art/asset.png'/></song>"); break;
                case ".cmake": Add(ext, "include(\"art/asset.png\")"); break;
                case ".desktop": Add(ext, "[Desktop Entry]\nType=Link\nURL=" + uri + "\nExec=ignored.exe"); break;
                case ".webloc": Add(ext, $"<plist><dict><key>URL</key><string>{uri}</string></dict></plist>"); break;
                // Binary fixtures, media and scene projects are tested separately.
                case ".blend" or ".psd" or ".psb" or ".prproj" or ".lnk" or ".glb" or ".gltf" or ".obj"
                    or ".mtl" or ".gd" or ".tres" or ".tscn" or ".mlt" or ".osp" or ".kdenlive" or ".rpp"
                    or ".m3u" or ".m3u8" or ".wpl" or ".xspf" or ".pls":
                    break;
                case ".odt" or ".ods" or ".odp" or ".odg" or ".ott" or ".ots" or ".otp" or ".otg":
                    Zip(ext, "content.xml", $"<root xmlns:xlink='http://www.w3.org/1999/xlink'><img xlink:href='{uri}'/><img xlink:href='Pictures/inside.png'/></root>"); break;
                case ".docx" or ".docm" or ".dotx" or ".dotm" or ".xlsx" or ".xlsm" or ".xltx" or ".xltm" or ".xlsb"
                    or ".pptx" or ".pptm" or ".potx" or ".potm" or ".ppsx" or ".ppsm" or ".vsdx" or ".vsdm":
                    Zip(ext, "_rels/.rels", $"<Relationships><Relationship TargetMode='External' Target='{uri}'/></Relationships>"); break;
                case ".html" or ".htm" or ".xhtml" or ".vue" or ".svelte" or ".php" or ".astro" or ".aspx" or ".jsp" or ".cshtml" or ".razor":
                    Add(ext, "<!-- <img src='absent.jpg'> --><img src='art/asset.png'/>"); break;
                case ".md" or ".mdown" or ".mdx" or ".rmd" or ".qmd" or ".markdown":
                    Add(ext, "![link](art/asset.png)"); break;
                case ".css" or ".scss" or ".sass" or ".less":
                    Add(ext, "/* url(fake.png) */ body{background:url(art/asset.png)}"); break;
                case ".js" or ".jsx" or ".ts" or ".tsx" or ".mjs" or ".cjs":
                    Add(ext, "import image from './art/asset.png';"); break;
                case ".webmanifest": Add(ext, """{"icons":[{"src":"art/asset.png"}]}"""); break;
                case ".txt": Add(ext, "art/asset.png\nno-path.png"); break;
                case ".csv": Add(ext, "a,\"art/asset.png\",\"a,b\",14.67"); break;
                case ".tsv": Add(ext, "a\tart/asset.png\t42"); break;
                case ".ini" or ".cfg" or ".conf" or ".toml" or ".properties": Add(ext, "file=\"art/asset.png\"\nnoise=ignore.png"); break;
                case ".yaml" or ".yml": Add(ext, "image: art/asset.png # test\nnoise: ignore.png"); break;
                case ".json" or ".jsonc": Add(ext, """{"image":"art/asset.png","other":"ignore.png"}"""); break;
                case ".ipynb": Add(ext, """{"cells":[{"cell_type":"markdown","source":["![i](art/asset.png)"]},{"cell_type":"code","source":["[x](fake.png)"]}]}"""); break;
                case ".rst": Add(ext, ".. image:: art/asset.png"); break;
                case ".adoc" or ".asciidoc": Add(ext, "image::art/asset.png[]"); break;
                case ".tex" or ".ltx": Add(ext, @"\includegraphics[width=3cm]{art/asset.png}"); break;
                case ".sln": Add(ext, "Project(\"{A}\") = \"App\", \"art/asset.png\", \"{B}\""); break;
                case ".slnx": Add(ext, "<Solution><Project Path='art/asset.png'/></Solution>"); break;
                case ".csproj" or ".vbproj" or ".fsproj" or ".vcxproj" or ".wixproj" or ".proj" or ".props" or ".targets":
                    Add(ext, "<Project><ItemGroup><Content Include='art/asset.png'/><PackageReference Include='Some.Package'/><Compile Include='**/*.cs'/></ItemGroup></Project>"); break;
                case ".resx": Add(ext, "<root><data type='System.Resources.ResXFileRef'><value>art/asset.png;System.Byte[]</value></data></root>"); break;
                case ".xaml" or ".axaml": Add(ext, "<Image Source='art/asset.png'/>"); break;
                case ".config": Add(ext, "<configuration><section configSource='art/asset.png'/></configuration>"); break;
                case ".qrc": Add(ext, "<RCC><qresource><file>art/asset.png</file></qresource></RCC>"); break;
                case ".ui": Add(ext, "<ui><pixmap>art/asset.png</pixmap></ui>"); break;
                case ".xsd": Add(ext, "<schema><include schemaLocation='art/asset.png'/></schema>"); break;
                case ".nuspec": Add(ext, "<package><files><file src='art/asset.png'/></files></package>"); break;
                case ".xml" or ".xslt" or ".xsl": Add(ext, "<root><include href='art/asset.png'/></root>"); break;
                case ".manifest": Add(ext, "<assembly><file name='art/asset.png'/></assembly>"); break;
                case ".asx" or ".wax" or ".wvx": Add(ext, "<asx><entry><ref href='art/asset.png'/></entry></asx>"); break;
                case ".smil" or ".smi": Add(ext, "<smil><img src='art/asset.png'/></smil>"); break;
                case ".b4s": Add(ext, $"<WinampXML><entry Playstring='{uri}'/></WinampXML>"); break;
                case ".ffconcat": Add(ext, "ffconcat version 1.0\nfile 'art/asset.png'"); break;
                case ".cue": Add(ext, "FILE \"art/asset.png\" WAVE"); break;
                case ".ardour": Add(ext, $"<Session><Sources><Source type='audio' origin='{target}'/></Sources></Session>"); break;
                case ".aup": Add(ext, $"<project><pcmaliasblockfile aliasfile='{target}'/></project>"); break;
                case ".als": Gzip(ext, "<Ableton><FileRef><RelativePath Value='art/asset.png'/><Path Value='old.png'/></FileRef></Ableton>"); break;
                case ".idml": Zip(ext, "Spreads/Spread_1.xml", $"<Spread><Link LinkResourceURI='{uri}'/><Link StoredState='Embedded' LinkResourceURI='ignore.png'/></Spread>"); break;
                case ".kra": Zip(ext, "maindoc.xml", "<DOC><layer nodetype='filelayer' source='art/asset.png'/></DOC>"); break;
                case ".sla": Add(ext, "<SCRIBUSUTF8NEW><PAGEOBJECT PFILE='art/asset.png'/></SCRIBUSUTF8NEW>"); break;
                case ".sla.gz": Gzip(ext, "<SCRIBUSUTF8NEW><PAGEOBJECT PFILE='art/asset.png'/></SCRIBUSUTF8NEW>"); break;
                case ".svg": Add(ext, "<svg><image href='art/asset.png'/></svg>"); break;
                case ".svgz": Gzip(ext, "<svg><image href='art/asset.png'/></svg>"); break;
                case ".mm": Add(ext, "<map><node LINK='art/asset.png'/></map>"); break;
                case ".drawio": Add(ext, "<mxGraphModel><mxCell style='image=art/asset.png;'/></mxGraphModel>"); break;
                case ".url": Add(ext, "[InternetShortcut]\nURL=" + uri); break;
                default: throw new Exception("Falta muestra para " + ext);
            }
        }
        var r = Scanner.Run(target, dir, default);
        foreach (var warning in r.Warnings) Console.WriteLine(warning);
        foreach (var broken in r.Broken) Console.WriteLine(broken);
        foreach (var ext in expected)
            check(r.Matches.Any(m => m.Source == source(ext)), "referencia local con " + ext);
        check(expected.Count + 21 == FormatCatalog.BaseGroups.Sum(g => g.Extensions.Split(' ').Length) && FormatCatalog.Extensions.Distinct().Count() == FormatCatalog.Extensions.Count, "catálogo completo sin duplicados");
        check(r.Broken.Count == 0 && r.Warnings.Count == 0 && r.SourceCount == expected.Count, "muestras sin falsos enlaces rotos ni avisos");
        var scope = Directory.CreateDirectory(p("project")).FullName;
        File.WriteAllText(p(@"project\demo.cue"), "FILE \"asset.wav\" WAVE");
        File.WriteAllText(p(@"project\asset.wav"), "");
        var next = Directory.CreateDirectory(p("new")).FullName;
        check(Scanner.Run(scope, dir, default).Simulate(next).Any(m => m.Source.EndsWith(".cue") && !m.AtRisk),
            "una pista relativa conserva su enlace al trasladar el proyecto");
    }
}
