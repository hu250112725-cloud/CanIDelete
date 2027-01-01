using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Tests")]

namespace CanIDelete;

// A family selects a parser. The same catalog drives dispatch, coverage, and search.
internal static class ExtendedCatalog
{
    private static readonly (string Family, FormatGroup Group)[] Formats =
    [
        ("office", new("Complementos, diapositivas y plantillas Office", ".xlam .ppam .sldx .sldm .thmx .vssx .vssm .vstx .vstm",
            "Relaciones externas declaradas en los archivos .rels del paquete Open XML.")),
        ("odf", new("OpenDocument adicional", ".odm .oth .odc .odf .odi .odb .otc .oti .otm",
            "Enlaces externos en content.xml y styles.xml de documentos empaquetados.")),
        ("flat", new("OpenDocument plano", ".fodt .fods .fodp .fodg",
            "Enlaces locales xlink:href en XML sin comprimir.")),
        ("ole", new("Office clásico de Windows", ".doc .dot .xls .xlt .xla .ppt .pps .pot",
            "Campos de Word, hipervínculos de Excel y destinos de PowerPoint en archivos binarios OLE. Lectura parcial.")),
        ("html", new("Plantillas HTML de servidor", ".twig .jinja .jinja2 .j2 .njk .ejs .hbs .handlebars .mustache .liquid .erb .rhtml .phtml .php3 .php4 .php5 .jspx .ascx .master .vbhtml .cfm .cfml .shtml .shtm .xht .tpl",
            "Atributos HTML literales en plantillas. Sin evaluar expresiones.")),
        ("html", new("Componentes y plantillas adicionales", ".riot .marko .wxml .tag .tagx .ftl .vm .vtl .gsp .jspf .pt .tt .tt2",
            "Atributos locales estáticos en marcado de componentes.")),
        ("md", new("Variantes de Markdown", ".mkd .mkdn .mkdown .mdwn .mdtext .mdtxt .livemd .mmd",
            "Enlaces e imágenes Markdown explícitos.")),
        ("css", new("Estilos y temas", ".styl .stylus .pcss .postcss .sss .qss .wxss .acss .uss .tss",
            "url() e importaciones literales CSS con extensión.")),
        ("js", new("Módulos y scripts web", ".mts .cts .es .es6 .jsm .jsfl .jsxinc",
            "Importaciones locales de JavaScript y TypeScript, require y URL con import.meta.url.")),
        ("xml", new("Proyectos MSBuild y .NET", ".shproj .projitems .vcxitems .vcxproj.filters .sqlproj .dbproj .dtproj .pyproj .jsproj .njsproj .esproj .wapproj .sfproj .ccproj .dcproj .xproj .rptproj .androidproj .vcproj .build .msbuild .publishproj .pubxml",
            "Referencias de proyecto, archivos incluidos e importaciones locales explícitas.")),
        ("xml", new("WiX y empaquetado de Windows", ".wxs .wxi .appxmanifest .appinstaller .application .vsto",
            "Atributos Source, Include, Uri y codebase de recursos locales.")),
        ("xml", new("Esquemas y transformaciones XML", ".xslfo .fo .wsdl .xbl .xpl .xproc .rng .sch .xul .xamlx .vsixmanifest .dita .ditamap .xlf .xliff .dbk .docbook .nxml .tei",
            "Enlaces href, src, fileref, schemaLocation, Source y otros campos explícitos.")),
        ("xml", new("Proyectos de compilación XML", ".cbp .workspace .cproject .project .uvproj .uvprojx .ewp .eww .lpi .lpk .dproj .groupproj .bdsproj .xpr",
            "Rutas de archivos y referencias explícitas en proyectos de Code::Blocks, Eclipse, Keil, Lazarus y otros editores.")),
        ("tex", new("Documentos TeX y estilos", ".latex .sty .cls .clo .dtx .ins .tikz .pgf .rnw .snw",
            "Entradas, bibliografías e imágenes con ruta literal en sintaxis TeX.")),
        ("doc", new("Manuales AsciiDoc y reStructuredText", ".asc .rest",
            "Directivas include e image en AsciiDoc o reStructuredText.")),
        ("include", new("C, cabeceras y sombreadores adicionales", ".c++ .h++ .cp .hp .ipp .tcc .tpp .txx .ixx .cppm .ccm .cxxm .pde .fx .fxh .cg .cginc .glslinc .vsh .fsh .gsh .geom .tesc .tese .comp .rchit .rahit .rgen .rmiss .rint .rcall .compute .metal .ush .usf .slang .glsli .clh .ispc .isph .osl",
            "Directivas #include locales entre comillas en texto. No se resuelven rutas del compilador.")),
        ("script", new("Scripts y herramientas de desarrollo", ".pyi .pyx .pxi .sage .ipy .rake .gemspec .ru .podspec .rbw .builder .luau .rockspec .rprofile .ksh .bashrc .zshrc .profile .bash_profile .zprofile .command",
            "Lecturas de archivos y cargas estáticas en dialectos de Python, Ruby, Lua, R y shell.")),
        ("unity", new("Unity en texto", ".unity .prefab .asset .mat .anim .controller .overridecontroller .mask .playable .spriteatlas .spriteatlasv2 .physicmaterial .physicsmaterial2d .terrainlayer .rendertexture .cubemap .flare .guiskin .fontsettings .preset .mixer .lighting .signal .giparams .shadervariants .meta",
            "GUID en YAML y metadatos .meta locales del mismo proyecto. Se omiten los recursos integrados de Unity.")),
        ("scene", new("Intercambio 3D y robótica", ".dae .x3d .urdf .sdf .mjcf .xacro .world",
            "Imágenes, texturas, inclusiones o mallas externas según el formato. Se excluyen paquetes ROS y recursos en línea.")),
        ("art", new("Cartografía y juegos 2D", ".tx .tps .plist .scml .scon .yy .yyp .gmx .pex .sif .sifz",
            "Imágenes, archivos de atlas, recursos de proyecto y capas externas de animación.")),
        ("media", new("Subtítulos, mezclas y vídeo", ".ass .ssa .avs .avsi .vpy .melt .xges .mpd .ism .ismc .ttml .dfxp",
            "Rutas de audio, vídeo, segmentos y recursos locales en subtítulos, guiones y montajes.")),
        ("play", new("Listas y sesiones multimedia", ".ram .m4u .strm .zpl .wmx .smil2 .sml",
            "Entradas locales de listas de texto, SMIL, Zune, ASX y listas de Windows Media.")),
        ("rhythm", new("Proyectos de juegos musicales", ".osu .osb .sm .ssc .dwi .bms .bme .bml .pms",
            "Rutas de audio, fondos, recursos de storyboard y campos de imagen.")),
        ("sound", new("Producción musical", ".mmpz .csd .orc .h2song .h2playlist .rpp-bak .rtracktemplate .ardour.bak",
            "Recursos y muestras referenciados por Csound, LMMS, Hydrogen, REAPER o Ardour.")),
        ("workspace", new("Herramientas y espacios de trabajo", ".code-workspace .sublime-project .sublime-workspace .slnf .xcconfig .xcfilelist .pbxproj .xcworkspacedata .gyp .gypi",
            "Rutas de archivos explícitas, esquemas de solución e inclusiones locales.")),
        ("notes", new("Manuales, bibliografías y referencias", ".org .typ .lyx .bib .bibtex .ris .enw .textile .pod .dox .roff .man .groff .troff",
            "Imágenes y archivos adjuntos de documentación técnica y bibliografías, según la sintaxis.")),
        ("model", new("Escenas 3D de texto", ".fbx .usd .wrl .vrml .iv .pov .inc .scad .pbrt .rib .mi .lux .lxs .rad",
            "Texturas externas en FBX ASCII y binario. Otros formatos admiten referencias locales de texto. USD requiere USDA.")),
        ("build", new("Scripts e instaladores de Windows", ".bat .cmd .iss .nsi .nsh .ahk .ahk2 .au3 .rc .rc2 .rcinc",
            "Llamadas estáticas, archivos de instalación, iconos, mapas de bits e inclusiones locales.")),
        ("build", new("Delphi, Pascal y compilación", ".dpr .dpk .pas .pp .lpr .pro .pri .prf .mk .mak .make .gradle .cmake.in .texi .texinfo",
            "Recursos, unidades e inclusiones locales en Pascal, qmake, make, Gradle, CMake y Texinfo.")),
        ("code", new("Lenguajes de programación", ".pl .pm .t .jl .ex .exs .hs .lhs .erl .hrl .clj .cljs .cljc .lisp .lsp .cl .scm .ss .rkt .ml .mli .tcl .tk .coffee .litcoffee .groovy .gvy .scala .swift .nim .nims .m",
            "Cargas de archivos e inclusiones con argumentos literales. No se infieren extensiones ni se ejecutan instrucciones.")),
        ("code", new("Ensamblador, Verilog y Fortran", ".v .vh .sv .svh .asm .s .nasm .a51 .f .for .f90 .f95 .f03 .f08",
            "Directivas locales include e incbin según el lenguaje.")),
    ];
    internal static IEnumerable<FormatGroup> Groups => Formats.Select(x => x.Group);
    private static readonly Dictionary<string,string> Index = Formats.SelectMany(x =>
        x.Group.Extensions.Split(' ').Select(ext => (ext,x.Family))).ToDictionary(x => x.ext,x => x.Family,StringComparer.OrdinalIgnoreCase);
    internal static readonly Dictionary<string,string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Makefile"] = ".mk", ["GNUmakefile"] = ".mk", ["CMakeLists.txt"] = ".cmake",
        ["Gemfile"] = ".rb", ["Rakefile"] = ".rb", ["Doxyfile"] = ".dox",
        ["Dockerfile"] = "docker", ["Containerfile"] = "docker",
        ["Jenkinsfile"] = ".groovy", ["Vagrantfile"] = ".rb"
    };
    private static readonly string[] Compound = Index.Keys.Where(e => e.LastIndexOf('.') > 0).Append(".sla.gz").ToArray();
    internal static string Extension(string path)
    {
        string name = Path.GetFileName(path);
        if (Names.ContainsKey(name)) return name;
        foreach (string ext in Compound) if (name.EndsWith(ext,StringComparison.OrdinalIgnoreCase)) return ext;
        return Path.GetExtension(name).ToLowerInvariant();
    }
    internal static string? Family(string ext) => Names.ContainsKey(ext) ? "named" : Index.GetValueOrDefault(ext);
    internal static string Title(string ext) => Names.ContainsKey(ext) ? "Archivo de proyecto reconocido por nombre" : FormatCatalog.Category(ext);
    internal static bool Literal(string path) => Family(Extension(path)) is "model" or "build" or "code" or "include" or "script"
        or "rhythm" or "named" or "sound" or "unity";
}
