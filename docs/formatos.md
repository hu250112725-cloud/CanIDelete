# Catálogo de compatibilidad

CanIDelete 0.6.0 reconoce 189 extensiones en 33 grupos. Cualquier archivo local puede ser el elemento revisado. Esta lista indica de qué archivos se extraen enlaces. La lectura de un archivo no implica que se entiendan todas las funciones de su programa. En **Compatibilidad** puedes buscar por extensión. En **Cobertura** se detalla lo ocurrido durante el último análisis.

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
| C, C++ y CUDA | `.c` `.cc` `.cpp` `.cxx` `.h` `.hpp` `.hxx` `.inl` `.ino` `.cu` `.cuh` | Cabeceras locales indicadas entre comillas en #include, sin resolver directorios del compilador. |
| Sombreadores | `.glsl` `.hlsl` `.hlsli` `.vert` `.frag` `.shader` | Directivas #include con ruta local entre comillas. |
| Scripts y datos | `.py` `.pyw` `.lua` `.rb` `.r` | Rutas literales con extensión en funciones habituales de Python, Lua, Ruby y R. No se ejecuta código. |
| Configuración de Godot | `.godot` `.gdshader` `.gdshaderinc` `.import` | Rutas literales res:// que se resuelven mediante project.godot. Se ignora la caché interna .godot. |
| Shell y compilación | `.sh` `.bash` `.zsh` `.cmake` | Inclusiones locales con source o punto y rutas explícitas de CMake. Se omiten variables. |
| Muestras e instrumentos | `.sfz` `.mmp` | Directiva sample de SFZ y fuentes de muestras en proyectos LMMS sin comprimir. |
| Enlaces de escritorio | `.desktop` `.webloc` | URLs locales de archivos de escritorio y marcadores XML de macOS. No se ejecutan comandos. |

## Cómo interpretar los resultados

- **Leídos** cuenta archivos que pudo procesar el lector de las referencias indicadas. Puede haber enlaces que ese lector no reconozca.
- **Lectura parcial** incluye los proyectos complejos y los formatos interpretados por patrones. Un texto, una lista o un archivo de configuración pueden mencionar un recurso aunque la aplicación ya no lo use.
- **Sin lector** incluye recursos que pueden ser destinos, como imágenes PNG. El programa no interpreta sus posibles vínculos salientes.
- **Lectura fallida** cuenta los archivos que el lector no pudo completar. **Avisos** también incluye carpetas inaccesibles y destinos sin verificar.

El lector PDF usa [PdfPig](https://github.com/UglyToad/PdfPig) para examinar anotaciones Link con destino de archivo local, referencias a otro documento o especificaciones externas de archivo, sin ejecutar sus acciones. Se limita a 48 MiB por documento y a un presupuesto acotado de operaciones sobre el árbol de páginas. Los enlaces escritos como texto, los PDF protegidos y otras acciones pueden quedar sin detectar.

Los proyectos de GIS, medios y programación pueden guardar rutas relativas a una carpeta de trabajo que solo conoce el programa original. Por defecto, se interpretan desde la carpeta del archivo. Para las rutas res:// se busca project.godot. No se evalúan comandos ni scripts.

Los documentos de texto y configuración admiten hasta 8 MiB. Los lectores de medios, diseño y escenas admiten hasta 16 MiB de texto o metadatos, con límites adicionales para los contenedores. Los ficheros de proyecto de gran tamaño pueden quedar fuera de la lectura. Los enlaces remotos, las expresiones dinámicas, los identificadores internos y las rutas de servidor pueden omitirse. No se ejecutan los archivos analizados.

Las pruebas de compatibilidad usan muestras mínimas que aíslan cada tipo de referencia. Hay verificaciones adicionales con proyectos de Blender y archivos públicos de Adobe. Estas pruebas no cubren todas las versiones de los programas.
