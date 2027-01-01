using System;
using System.Collections.Generic;
using System.Linq;

namespace CanIDelete;

public sealed record FormatGroup(string Name, string Extensions, string Scope)
{
    public bool Matches(string search) => Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
        Extensions.Contains(search, StringComparison.OrdinalIgnoreCase) || Scope.Contains(search, StringComparison.OrdinalIgnoreCase);
}

public static class FormatCatalog
{
    internal static IReadOnlyList<FormatGroup> BaseGroups { get; } = new FormatGroup[]
    {
        new("Documentos de Office y Visio", ".docx .docm .dotx .dotm .xlsx .xlsm .xltx .xltm .xlsb .pptx .pptm .potx .potm .ppsx .ppsm .vsdx .vsdm",
            "Relaciones externas en archivos .rels. Quedan fuera las macros y fórmulas sin relación externa."),
        new("OpenDocument", ".odt .ods .odp .odg .ott .ots .otp .otg",
            "Rutas externas explícitas en content.xml y styles.xml. Se omiten los recursos incrustados."),
        new("Web y Markdown", ".html .htm .md .markdown .css .svg",
            "Referencias HTML, srcset, estilos en línea, imágenes Markdown, enlaces SVG y URL e importaciones CSS."),
        new("Plantillas web", ".xhtml .vue .svelte .php .astro .aspx .jsp .cshtml .razor",
            "Atributos HTML estáticos. No se evalúan expresiones del servidor ni enlaces construidos en ejecución."),
        new("Markdown extendido", ".mdx .mdown .qmd .rmd",
            "Enlaces e imágenes Markdown. No se ejecutan los bloques de código."),
        new("Preprocesadores de estilos", ".scss .sass .less",
            "Rutas literales con extensión en url() y @import. No se resuelven variables."),
        new("JavaScript y TypeScript", ".js .jsx .ts .tsx .mjs .cjs",
            "Rutas relativas, require y new URL con import.meta.url. También se reconoce TSX de Tiled en XML."),
        new("Manifiestos web", ".webmanifest",
            "Iconos, capturas y accesos directos."),
        new("Texto y tablas", ".txt .csv .tsv",
            "Rutas en una línea o celda completa con separador de carpetas. Pueden ser menciones informativas."),
        new("Configuración", ".ini .cfg .conf .toml .properties .yaml .yml .json .jsonc",
            "Campos de ruta como file, path, image o src. Solo claves reconocidas y valores literales."),
        new("Documentación y cuadernos", ".tex .ltx .rst .adoc .asciidoc .ipynb",
            "Inclusiones e imágenes explícitas con extensión. En Jupyter se examinan las celdas Markdown."),
        new("Proyectos de Visual Studio", ".sln .slnx .csproj .vbproj .fsproj .vcxproj .wixproj .proj .props .targets .nuspec",
            "Proyectos y archivos declarados. Sin expansión de variables, patrones ni paquetes."),
        new("XML e interfaces", ".xml .xaml .axaml .resx .config .xsl .xslt .xsd .manifest .ui .qrc",
            "Atributos de recursos, ubicaciones de esquemas, referencias de interfaz y archivos externos."),
        new("Listas de reproducción", ".m3u .m3u8 .pls .wpl .xspf .asx .wax .wvx .smil .smi .b4s",
            "Pistas y medios locales declarados. Se omiten las transmisiones de red."),
        new("Edición de audio y vídeo", ".kdenlive .mlt .osp .rpp .cue .ffconcat",
            "Recursos de producción, archivos de clips y directivas de medios locales."),
        new("Estaciones de audio", ".als .ardour .aup",
            "Ableton Live FileRef, orígenes absolutos de audio en Ardour y alias o rutas explícitas de bloques de Audacity clásico."),
        new("Escenas 3D", ".gltf .glb .obj .mtl",
            "Imágenes y búferes externos glTF, materiales de OBJ y mapas de texturas."),
        new("Godot", ".tscn .tres .gd",
            "Recursos externos y cargas literales. Las rutas res:// requieren project.godot."),
        new("Diseño y publicación", ".idml .sla .sla.gz .kra .svgz .mm .drawio",
            "Enlaces de páginas de InDesign o Scribus, capas de archivo, imágenes y enlaces. Solo diagramas draw.io sin comprimir."),
        new("Proyectos creativos", ".blend .psd .psb .prproj",
            "Recursos externos de Blender, objetos vinculados de Photoshop y rutas de medios de Premiere."),
        new("Accesos directos", ".lnk .url",
            "Destinos locales de Windows. No se ejecutan los accesos directos."),
        new("Documentos enlazados", ".pdf .rtf",
            "Anotaciones de enlace a archivos locales en PDF, sin ejecutar acciones. Campos de hipervínculo e inclusión entre comillas en RTF."),
        new("Cartografía y GIS", ".qgs .qgz .qlr .kml .gpx .vrt .gml",
            "Fuentes locales de QGIS y GDAL, enlaces e imágenes externas de mapas. Se omiten servicios y conexiones de bases de datos."),
        new("Mapas y texturas de juegos", ".tmx .tmj .tsj .atlas .fnt",
            "Conjuntos, imágenes y plantillas de Tiled, atlas de Spine y páginas de fuentes BMFont en texto o XML."),
        new("Montaje y efectos", ".aepx .fcpxml .xmeml .otio .edl",
            "Medios de After Effects XML, Final Cut, OpenTimelineIO y las directivas SOURCE FILE de listas EDL."),
        new("Escenas de producción", ".ma .usda",
            "Referencias y texturas de Maya ASCII y rutas externas delimitadas por @ en USD ASCII."),
        new("Go, Rust y Zig", ".go .rs .zig",
            "go:embed con un archivo, include!, include_bytes!, include_str!, atributo path y @embedFile o @import locales."),
        new("Java y Kotlin", ".java .kt .kts",
            "File, FileInputStream, FileReader, Paths.get y Path.of con argumento literal. La base puede variar en ejecución."),
        new("C#, F# y Visual Basic", ".cs .csx .fs .fsx .vb .vbs",
            "Lecturas de archivos, #load y OpenTextFile según lenguaje. Se toma la carpeta del código como base."),
        new("PowerShell", ".ps1 .psm1 .psd1",
            "Inclusiones por punto y Get-Content con ruta absoluta o $PSScriptRoot. No se ejecuta ningún script."),
        new("Dart", ".dart",
            "Directivas import, export y part con ruta local. Sin paquetes ni bibliotecas del sistema."),
        new("C, C++ y CUDA", ".c .cc .cpp .cxx .h .hh .hpp .hxx .inl .ino .cu .cuh",
            "Cabeceras locales indicadas entre comillas en #include, sin resolver directorios del compilador."),
        new("Sombreadores", ".glsl .hlsl .hlsli .vert .frag .shader",
            "Directivas #include con ruta local entre comillas."),
        new("Scripts y datos", ".py .pyw .lua .rb .r",
            "Rutas literales con extensión en funciones habituales de Python, Lua, Ruby y R. No se ejecuta código."),
        new("Configuración de Godot", ".godot .gdshader .gdshaderinc .import",
            "Rutas literales res:// que se resuelven mediante project.godot. Se ignora la caché interna .godot."),
        new("Shell y compilación", ".sh .bash .zsh .cmake",
            "Inclusiones locales con source o punto y rutas explícitas de CMake. Se omiten variables."),
        new("Muestras e instrumentos", ".sfz .mmp",
            "Directiva sample de SFZ y fuentes de muestras en proyectos LMMS sin comprimir."),
        new("Enlaces de escritorio", ".desktop .webloc",
            "URLs locales de archivos de escritorio y marcadores XML de macOS. No se ejecutan comandos."),
    };
    public static IReadOnlyList<FormatGroup> Groups { get; } = BaseGroups.Concat(ExtendedCatalog.Groups).ToArray();
    private static readonly Dictionary<string,string> Categories = Groups
        .SelectMany(g => g.Extensions.Split(' ').Select(ext => (ext, g.Name)))
        .ToDictionary(x => x.ext,x => x.Name,StringComparer.OrdinalIgnoreCase);
    public static IReadOnlyList<string> Extensions { get; } = Categories.Keys.ToArray();
    public static string Category(string extension) => Categories.GetValueOrDefault(extension,"Sin lector");
}
