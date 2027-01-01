# Catálogo de compatibilidad

CanIDelete 0.8.0 reconoce 626 extensiones en 69 grupos. Cualquier archivo local puede ser el elemento revisado. Esta lista indica de qué archivos se extraen enlaces. La lectura de un archivo no implica que se entiendan todas las funciones de su programa. En **Compatibilidad** puedes buscar por extensión. En **Cobertura** se detalla lo ocurrido durante el último análisis.

![Catálogo de formatos](compatibilidad.png)

| Grupo | Extensiones | Qué busca |
|---|---|---|
| Documentos de Office y Visio | `.docx` `.docm` `.dotx` `.dotm` `.xlsx` `.xlsm` `.xltx` `.xltm` `.xlsb` `.pptx` `.pptm` `.potx` `.potm` `.ppsx` `.ppsm` `.vsdx` `.vsdm` | Relaciones externas en archivos .rels. Quedan fuera las macros y fórmulas sin relación externa. |
| OpenDocument | `.odt` `.ods` `.odp` `.odg` `.ott` `.ots` `.otp` `.otg` | Rutas externas explícitas en content.xml y styles.xml. Se omiten los recursos incrustados. |
| Web y Markdown | `.html` `.htm` `.md` `.markdown` `.css` `.svg` | Enlaces habituales, fuentes de imagen, objetos, carteles, url() e importaciones CSS según el formato. |
| Plantillas web | `.xhtml` `.vue` `.svelte` `.php` `.astro` `.aspx` `.jsp` `.cshtml` `.razor` | Atributos HTML estáticos. No se evalúan expresiones del servidor ni enlaces construidos en ejecución. |
| Markdown extendido | `.mdx` `.mdown` `.qmd` `.rmd` | Enlaces e imágenes Markdown. No se ejecutan los bloques de código. |
| Preprocesadores de estilos | `.scss` `.sass` `.less` | Rutas literales con extensión en url() y @import. No se resuelven variables. |
| JavaScript y TypeScript | `.js` `.jsx` `.ts` `.tsx` `.mjs` `.cjs` | Importaciones y require con ruta relativa y extensión, y new URL con import.meta.url. Sin resolución de paquetes. |
| Manifiestos web | `.webmanifest` | Iconos, capturas y accesos directos. |
| Texto y tablas | `.txt` `.csv` `.tsv` | Rutas en una línea o celda completa con separador de carpetas. Pueden ser menciones informativas. |
| Configuración | `.ini` `.cfg` `.conf` `.toml` `.properties` `.yaml` `.yml` `.json` `.jsonc` | Campos de ruta como file, path, image o src. Solo claves reconocidas y valores literales. |
| Documentación y cuadernos | `.tex` `.ltx` `.rst` `.adoc` `.asciidoc` `.ipynb` | Inclusiones e imágenes explícitas con extensión. En Jupyter se examinan las celdas Markdown. |
| Proyectos de Visual Studio | `.sln` `.slnx` `.csproj` `.vbproj` `.fsproj` `.vcxproj` `.wixproj` `.proj` `.props` `.targets` `.nuspec` | Proyectos y archivos declarados. Sin expansión de variables, patrones ni paquetes. |
| XML e interfaces | `.xml` `.xaml` `.axaml` `.resx` `.config` `.xsl` `.xslt` `.xsd` `.manifest` `.ui` `.qrc` | Atributos de recursos, ubicaciones de esquemas, referencias de interfaz y archivos externos. |
| Listas de reproducción | `.m3u` `.m3u8` `.pls` `.wpl` `.xspf` `.asx` `.wax` `.wvx` `.smil` `.smi` `.b4s` | Pistas y medios locales declarados. Se omiten las transmisiones de red. |
| Edición de audio y vídeo | `.kdenlive` `.mlt` `.osp` `.rpp` `.cue` `.ffconcat` | Recursos de producción, archivos de clips y directivas de medios locales. |
| Estaciones de audio | `.als` `.ardour` `.aup` | Ableton Live FileRef, orígenes absolutos de audio en Ardour y alias o rutas explícitas de bloques de Audacity clásico. |
| Escenas 3D | `.gltf` `.glb` `.obj` `.mtl` | Imágenes y búferes externos glTF, materiales de OBJ y mapas de texturas. |
| Godot | `.tscn` `.tres` `.gd` | Recursos externos y cargas literales. Las rutas res:// requieren project.godot. |
| Diseño y publicación | `.idml` `.sla` `.sla.gz` `.kra` `.svgz` `.mm` `.drawio` | Enlaces de páginas de InDesign o Scribus, capas de archivo, imágenes y enlaces. Solo diagramas draw.io sin comprimir. |
| Proyectos creativos | `.blend` `.psd` `.psb` `.prproj` | Recursos externos de Blender, objetos vinculados de Photoshop y rutas de medios de Premiere. |
| Accesos directos | `.lnk` `.url` | Destinos locales de Windows. No se ejecutan los accesos directos. |
| Documentos enlazados | `.pdf` `.rtf` | Anotaciones de enlace a archivos locales en PDF, sin ejecutar acciones. Campos de hipervínculo e inclusión entre comillas en RTF. |
| Cartografía y GIS | `.qgs` `.qgz` `.qlr` `.kml` `.gpx` `.vrt` `.gml` | Fuentes locales de QGIS y GDAL, enlaces e imágenes externas de mapas. Se omiten servicios y conexiones de bases de datos. |
| Mapas y texturas de juegos | `.tmx` `.tmj` `.tsj` `.atlas` `.fnt` | Conjuntos, imágenes y plantillas de Tiled, atlas de Spine y páginas de fuentes BMFont en texto o XML. |
| Montaje y efectos | `.aepx` `.fcpxml` `.xmeml` `.otio` `.edl` | Medios de After Effects XML, Final Cut, OpenTimelineIO y las directivas SOURCE FILE de listas EDL. |
| Escenas de producción | `.ma` `.usda` | Referencias y texturas de Maya ASCII y rutas externas delimitadas por @ en USD ASCII. |
| Go, Rust y Zig | `.go` `.rs` `.zig` | go:embed de archivo único, macros include e include_bytes, atributo path, @embedFile e importaciones locales. |
| Java y Kotlin | `.java` `.kt` `.kts` | Constructores de archivos y lectores, Paths.get y Path.of con argumento literal. |
| C#, F# y Visual Basic | `.cs` `.csx` `.fs` `.fsx` `.vb` `.vbs` | File, #load, Open y OpenTextFile según el lenguaje. |
| PowerShell | `.ps1` `.psm1` `.psd1` | Inclusiones por punto y Get-Content con rutas absolutas o relativas a $PSScriptRoot. |
| Dart | `.dart` | import, export y part locales. Se omiten paquetes y bibliotecas del sistema. |
| C, C++ y CUDA | `.c` `.cc` `.cpp` `.cxx` `.h` `.hh` `.hpp` `.hxx` `.inl` `.ino` `.cu` `.cuh` | Cabeceras locales indicadas entre comillas en #include, sin resolver directorios del compilador. |
| Sombreadores | `.glsl` `.hlsl` `.hlsli` `.vert` `.frag` `.shader` | Directivas #include con ruta local entre comillas. |
| Scripts y datos | `.py` `.pyw` `.lua` `.rb` `.r` | Rutas literales con extensión en funciones habituales de Python, Lua, Ruby y R. No se ejecuta código. |
| Configuración de Godot | `.godot` `.gdshader` `.gdshaderinc` `.import` | Rutas literales res:// que se resuelven mediante project.godot. Se ignora la caché interna .godot. |
| Shell y compilación | `.sh` `.bash` `.zsh` `.cmake` | Inclusiones locales con source o punto y rutas explícitas de CMake. Se omiten variables. |
| Muestras e instrumentos | `.sfz` `.mmp` | Directiva sample de SFZ y fuentes de muestras en proyectos LMMS sin comprimir. |
| Enlaces de escritorio | `.desktop` `.webloc` | URLs locales de archivos de escritorio y marcadores XML de macOS. No se ejecutan comandos. |

| Complementos, diapositivas y plantillas Office | `.xlam` `.ppam` `.sldx` `.sldm` `.thmx` `.vssx` `.vssm` `.vstx` `.vstm` | Relaciones externas declaradas en los archivos .rels del paquete Open XML. |
| OpenDocument adicional | `.odm` `.oth` `.odc` `.odf` `.odi` `.odb` `.otc` `.oti` `.otm` | Enlaces externos en content.xml y styles.xml de documentos empaquetados. |
| OpenDocument plano | `.fodt` `.fods` `.fodp` `.fodg` | Enlaces locales xlink:href en XML sin comprimir. |
| Office clásico de Windows | `.doc` `.dot` `.xls` `.xlt` `.xla` `.ppt` `.pps` `.pot` | Campos de Word, hipervínculos de Excel y destinos de PowerPoint en archivos binarios OLE. Lectura parcial. |
| Plantillas HTML de servidor | `.twig` `.jinja` `.jinja2` `.j2` `.njk` `.ejs` `.hbs` `.handlebars` `.mustache` `.liquid` `.erb` `.rhtml` `.phtml` `.php3` `.php4` `.php5` `.jspx` `.ascx` `.master` `.vbhtml` `.cfm` `.cfml` `.shtml` `.shtm` `.xht` `.tpl` | Atributos HTML literales en plantillas. Sin evaluar expresiones. |
| Componentes y plantillas adicionales | `.riot` `.marko` `.wxml` `.tag` `.tagx` `.ftl` `.vm` `.vtl` `.gsp` `.jspf` `.pt` `.tt` `.tt2` | Atributos locales estáticos en marcado de componentes. |
| Variantes de Markdown | `.mkd` `.mkdn` `.mkdown` `.mdwn` `.mdtext` `.mdtxt` `.livemd` `.mmd` | Enlaces e imágenes Markdown explícitos. |
| Estilos y temas | `.styl` `.stylus` `.pcss` `.postcss` `.sss` `.qss` `.wxss` `.acss` `.uss` `.tss` | url() e importaciones literales CSS con extensión. |
| Módulos y scripts web | `.mts` `.cts` `.es` `.es6` `.jsm` `.jsfl` `.jsxinc` | Importaciones locales de JavaScript y TypeScript, require y URL con import.meta.url. |
| Proyectos MSBuild y .NET | `.shproj` `.projitems` `.vcxitems` `.vcxproj.filters` `.sqlproj` `.dbproj` `.dtproj` `.pyproj` `.jsproj` `.njsproj` `.esproj` `.wapproj` `.sfproj` `.ccproj` `.dcproj` `.xproj` `.rptproj` `.androidproj` `.vcproj` `.build` `.msbuild` `.publishproj` `.pubxml` | Referencias de proyecto, archivos incluidos e importaciones locales explícitas. |
| WiX y empaquetado de Windows | `.wxs` `.wxi` `.appxmanifest` `.appinstaller` `.application` `.vsto` | Atributos Source, Include, Uri y codebase de recursos locales. |
| Esquemas y transformaciones XML | `.xslfo` `.fo` `.wsdl` `.xbl` `.xpl` `.xproc` `.rng` `.sch` `.xul` `.xamlx` `.vsixmanifest` `.dita` `.ditamap` `.xlf` `.xliff` `.dbk` `.docbook` `.nxml` `.tei` | Enlaces href, src, fileref, schemaLocation, Source y otros campos explícitos. |
| Proyectos de compilación XML | `.cbp` `.workspace` `.cproject` `.project` `.uvproj` `.uvprojx` `.ewp` `.eww` `.lpi` `.lpk` `.dproj` `.groupproj` `.bdsproj` `.xpr` | Rutas de archivos y referencias explícitas en proyectos de Code::Blocks, Eclipse, Keil, Lazarus y otros editores. |
| Documentos TeX y estilos | `.latex` `.sty` `.cls` `.clo` `.dtx` `.ins` `.tikz` `.pgf` `.rnw` `.snw` | Entradas, bibliografías e imágenes con ruta literal en sintaxis TeX. |
| Manuales AsciiDoc y reStructuredText | `.asc` `.rest` | Directivas include e image en AsciiDoc o reStructuredText. |
| C, cabeceras y sombreadores adicionales | `.c++` `.h++` `.cp` `.hp` `.ipp` `.tcc` `.tpp` `.txx` `.ixx` `.cppm` `.ccm` `.cxxm` `.pde` `.fx` `.fxh` `.cg` `.cginc` `.glslinc` `.vsh` `.fsh` `.gsh` `.geom` `.tesc` `.tese` `.comp` `.rchit` `.rahit` `.rgen` `.rmiss` `.rint` `.rcall` `.compute` `.metal` `.ush` `.usf` `.slang` `.glsli` `.clh` `.ispc` `.isph` `.osl` | Directivas #include locales entre comillas en texto. No se resuelven rutas del compilador. |
| Scripts y herramientas de desarrollo | `.pyi` `.pyx` `.pxi` `.sage` `.ipy` `.rake` `.gemspec` `.ru` `.podspec` `.rbw` `.builder` `.luau` `.rockspec` `.rprofile` `.ksh` `.bashrc` `.zshrc` `.profile` `.bash_profile` `.zprofile` `.command` | Lecturas de archivos y cargas estáticas en dialectos de Python, Ruby, Lua, R y shell. |
| Unity en texto | `.unity` `.prefab` `.asset` `.mat` `.anim` `.controller` `.overridecontroller` `.mask` `.playable` `.spriteatlas` `.spriteatlasv2` `.physicmaterial` `.physicsmaterial2d` `.terrainlayer` `.rendertexture` `.cubemap` `.flare` `.guiskin` `.fontsettings` `.preset` `.mixer` `.lighting` `.signal` `.giparams` `.shadervariants` `.meta` | GUID en YAML y metadatos .meta locales del mismo proyecto. Se omiten los recursos integrados de Unity. |
| Intercambio 3D y robótica | `.dae` `.x3d` `.urdf` `.sdf` `.mjcf` `.xacro` `.world` | Imágenes, texturas, inclusiones o mallas externas según el formato. Se excluyen paquetes ROS y recursos en línea. |
| Cartografía y juegos 2D | `.tx` `.tps` `.plist` `.scml` `.scon` `.yy` `.yyp` `.gmx` `.pex` `.sif` `.sifz` | Imágenes, archivos de atlas, recursos de proyecto y capas externas de animación. |
| Subtítulos, mezclas y vídeo | `.ass` `.ssa` `.avs` `.avsi` `.vpy` `.melt` `.xges` `.mpd` `.ism` `.ismc` `.ttml` `.dfxp` | Rutas de audio, vídeo, segmentos y recursos locales en subtítulos, guiones y montajes. |
| Listas y sesiones multimedia | `.ram` `.m4u` `.strm` `.zpl` `.wmx` `.smil2` `.sml` | Entradas locales de listas de texto, SMIL, Zune, ASX y listas de Windows Media. |
| Proyectos de juegos musicales | `.osu` `.osb` `.sm` `.ssc` `.dwi` `.bms` `.bme` `.bml` `.pms` | Rutas de audio, fondos, recursos de storyboard y campos de imagen. |
| Producción musical | `.mmpz` `.csd` `.orc` `.h2song` `.h2playlist` `.rpp-bak` `.rtracktemplate` `.ardour.bak` | Recursos y muestras referenciados por Csound, LMMS, Hydrogen, REAPER o Ardour. |
| Herramientas y espacios de trabajo | `.code-workspace` `.sublime-project` `.sublime-workspace` `.slnf` `.xcconfig` `.xcfilelist` `.pbxproj` `.xcworkspacedata` `.gyp` `.gypi` | Rutas de archivos explícitas, esquemas de solución e inclusiones locales. |
| Manuales, bibliografías y referencias | `.org` `.typ` `.lyx` `.bib` `.bibtex` `.ris` `.enw` `.textile` `.pod` `.dox` `.roff` `.man` `.groff` `.troff` | Imágenes y archivos adjuntos de documentación técnica y bibliografías, según la sintaxis. |
| Escenas 3D de texto | `.fbx` `.usd` `.wrl` `.vrml` `.iv` `.pov` `.inc` `.scad` `.pbrt` `.rib` `.mi` `.lux` `.lxs` `.rad` | Texturas externas en FBX ASCII y binario. Otros formatos admiten referencias locales de texto. USD requiere USDA. |
| Scripts e instaladores de Windows | `.bat` `.cmd` `.iss` `.nsi` `.nsh` `.ahk` `.ahk2` `.au3` `.rc` `.rc2` `.rcinc` | Llamadas estáticas, archivos de instalación, iconos, mapas de bits e inclusiones locales. |
| Delphi, Pascal y compilación | `.dpr` `.dpk` `.pas` `.pp` `.lpr` `.pro` `.pri` `.prf` `.mk` `.mak` `.make` `.gradle` `.cmake.in` `.texi` `.texinfo` | Recursos, unidades e inclusiones locales en Pascal, qmake, make, Gradle, CMake y Texinfo. |
| Lenguajes de programación | `.pl` `.pm` `.t` `.jl` `.ex` `.exs` `.hs` `.lhs` `.erl` `.hrl` `.clj` `.cljs` `.cljc` `.lisp` `.lsp` `.cl` `.scm` `.ss` `.rkt` `.ml` `.mli` `.tcl` `.tk` `.coffee` `.litcoffee` `.groovy` `.gvy` `.scala` `.swift` `.nim` `.nims` `.m` | Cargas de archivos e inclusiones con argumentos literales. No se infieren extensiones ni se ejecutan instrucciones. |
| Ensamblador, Verilog y Fortran | `.v` `.vh` `.sv` `.svh` `.asm` `.s` `.nasm` `.a51` `.f` `.for` `.f90` `.f95` `.f03` `.f08` | Directivas locales include e incbin según el lenguaje. |

## Nombres especiales y reglas propias

Se reconoce el nombre completo de Makefile, GNUmakefile, CMakeLists.txt, Dockerfile, Containerfile, Gemfile, Rakefile, Doxyfile, Jenkinsfile y Vagrantfile. Esto permite aplicar la sintaxis concreta aunque falte la extensión o el sufijo sea genérico. Dockerfile y Containerfile admiten COPY de un único archivo literal. Se toma como base la carpeta del archivo.

El editor local permite registrar hasta 256 extensiones de texto adicionales. Ofrece lectores de JSON/JSONC, XML, HTML, Markdown, CSS, INI, YAML, TOML, rutas en texto, CSV, TSV, JavaScript, Python, Lua, Ruby, C/C++, shell, LaTeX y reStructuredText. Los lectores integrados tienen prioridad. Una regla personalizada no convierte un archivo binario a texto.

## Alcance de los lectores nuevos

- **Unity**. Solo documentos con cabecera YAML y metadatos de texto. Se buscan identificadores locales en el ámbito elegido. Los GUID ambiguos o sin resolver aparecen en Avisos. Si falta el recurso pero permanece el archivo de identidad, puede aparecer un enlace roto. Los ZIP incluyen los metadatos asociados que se hayan podido leer. Consulta la [documentación de Unity sobre las identidades locales](https://docs.unity3d.com/es/current/ScriptReference/AssetDatabase.TryGetGUIDAndLocalFileIdentifier.html).
- **Office clásico**. Se abren los flujos de almacenamiento de Windows en modo lectura. Word reconoce instrucciones de campo entre comillas en texto contiguo. Excel reconoce registros [HLink de BIFF8](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-xls/f0b9de34-b147-4f96-a1a3-ac21f6fd48fa) y PowerPoint destinos [TargetAtom](https://learn.microsoft.com/en-us/openspecs/office_file_formats/ms-ppt/6a846168-0015-4544-a3c3-45f56e9577d8). Quedan fuera fórmulas calculadas, objetos incrustados y documentos cifrados. El límite es 256 MiB por archivo y 32 MiB por flujo.
- **Modelos y escenas**. [FBX binario](https://code.blender.org/2013/08/fbx-binary-file-format-specification/) se recorre por nodos, sin descomprimir la geometría. Se da prioridad a rutas relativas y se evitan rutas de texturas que llevan contenido incrustado. Los archivos USD binarios quedan fuera.
- **Código y proyectos**. Se comprueban literales explícitos en instrucciones compatibles. Las rutas suelen resolverse desde el archivo de origen. El directorio de trabajo, las variables, los paquetes de terceros y los buscadores de recursos pueden cambiar el resultado. El lector de texto ampliado admite hasta 8 MiB de entrada. Los proyectos comprimidos tienen además un límite al descomprimir.
- **Web**. El lector HTML admite atributos srcset e imagesrcset, estilos en línea y bloques de estilo. TSX puede contener TypeScript o XML de Tiled. Se usa la cabecera para distinguirlos.

## Cómo interpretar los resultados

Los lectores de código incorporados en 0.7 son parciales. Leen texto hasta 8 MiB, omiten líneas de más de 4096 caracteres y limitan las rutas únicas a 5000. Buscan literales habituales en una sola línea. Las cadenas construidas, las variables y los comentarios complejos pueden provocar omisiones o falsas coincidencias. Las extensiones del catálogo indican lectura de referencias. Para crear una copia corregida, consulta [los 16 formatos de reconexión](../README.md#recuperar-un-enlace-roto).

- **Leídos** cuenta archivos que pudo procesar el lector de las referencias indicadas. Puede haber enlaces que ese lector no reconozca.
- **Lectura parcial** incluye los proyectos complejos y los formatos interpretados por patrones. Un texto, una lista o un archivo de configuración pueden mencionar un recurso aunque la aplicación ya no lo use.
- **Sin lector** incluye recursos que pueden ser destinos, como imágenes PNG. El programa no interpreta sus posibles vínculos salientes.
- **Lectura fallida** cuenta los archivos que el lector no pudo completar. **Avisos** también incluye carpetas inaccesibles y destinos sin verificar.

El lector PDF usa [PdfPig](https://github.com/UglyToad/PdfPig) para examinar anotaciones Link con destino de archivo local, referencias a otro documento o especificaciones externas de archivo, sin ejecutar sus acciones. Se limita a 48 MiB por documento y a un presupuesto acotado de operaciones sobre el árbol de páginas. Los enlaces escritos como texto, los PDF protegidos y otras acciones pueden quedar sin detectar.

Los proyectos de GIS, medios y programación pueden guardar rutas relativas a una carpeta de trabajo que solo conoce el programa original. Por defecto, se interpretan desde la carpeta del archivo. Para las rutas res:// se busca project.godot. No se evalúan comandos ni scripts.

Los documentos de texto y configuración admiten hasta 8 MiB. Los lectores de medios, diseño y escenas admiten hasta 16 MiB de texto o metadatos, con límites adicionales para los contenedores. Los ficheros de proyecto de gran tamaño pueden quedar fuera de la lectura. Los enlaces remotos, las expresiones dinámicas, los identificadores internos y las rutas de servidor pueden omitirse. No se ejecutan los archivos analizados.

Las pruebas de compatibilidad usan muestras mínimas que aíslan cada tipo de referencia. Hay verificaciones adicionales con proyectos de Blender y archivos públicos de Adobe. Estas pruebas no cubren todas las versiones de los programas.
