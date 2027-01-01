# CanIDelete 0.8.0

Inspector de dependencias para Windows x64. Averigua qué documentos apuntan a un archivo o carpeta y estima qué pasaría si lo borrases o movieses. El análisis y la simulación son de solo lectura. **Que no se detecten enlaces no garantiza que sea seguro borrar.**

[Última versión publicada para Windows x64](https://github.com/hu250112725-cloud/CanIDelete/releases/latest) · [Pruebas en Windows](https://github.com/hu250112725-cloud/CanIDelete/actions/workflows/windows.yml) · [Licencia Apache 2.0](LICENSE) · [Créditos (NOTICE)](NOTICE)

[Catálogo de 626 extensiones](docs/formatos.md) · [Cambios de esta compilación](CHANGELOG.md)

![CanIDelete muestra dónde se usa un logotipo y la línea que lo enlaza](docs/inspector.png)

## Compatibilidad en la versión 0.8

CanIDelete busca referencias en **626 extensiones** y reconoce **10 nombres de archivo** de desarrollo, entre ellos Dockerfile, Makefile y CMakeLists.txt. Un archivo de cualquier extensión puede ser el destino del análisis. La lectura de un formato puede ser parcial.

- **Documentos**. Se añaden campos e hipervínculos de Word, Excel y PowerPoint binarios, documentos OpenDocument planos, plantillas y complementos.
- **Juegos y 3D**. Las escenas de Unity en texto se vinculan a sus recursos mediante los GUID de los archivos `.meta`. Se reconocen texturas externas en FBX ASCII y binario, COLLADA, X3D y otros formatos de renderizado.
- **Web y código**. Hay lectores para más lenguajes, instaladores, proyectos de compilación, plantillas, imágenes adaptables en HTML y CSS incrustado.
- **Multimedia**. Nuevos lectores para proyectos de animación, sesiones de audio, subtítulos, listas de reproducción y juegos musicales.

### Añadir tu propia extensión

Si una aplicación guarda un documento JSON con una extensión especial, abre **Compatibilidad → Añadir extensión**, escribe la extensión y elige **JSON / JSONC**. Guarda la regla y pulsa **F5** en el análisis. Puedes elegir entre 19 lectores de texto. Para quitar una regla, abre el editor de extensiones, escribe el sufijo y pulsa **Quitar**.

![Asignación de una extensión propia al lector JSON](docs/lectores.png)

El editor guarda únicamente las asociaciones en `%LOCALAPPDATA%\CanIDelete\lectores.json`. No instala complementos ni ejecuta programas. El formato real debe coincidir con el lector elegido. Para consultar los límites y ejemplos por familia, abre el [catálogo](docs/formatos.md).

## Tres formas de empezar

**Buscar duplicados** compara archivos de la carpeta elegida y muestra qué documentos usan cada copia. Una foto enlazada desde una presentación y su copia en otra carpeta pueden tener el mismo contenido y usos distintos. Para ver este caso, pulsa **Probar ejemplo → Duplicados**.

![Dos grupos de duplicados en el proyecto de ejemplo, con una portada en uso y tres copias para revisar](docs/duplicados.png)

**Elegir archivo o carpeta** permite comprobar quién usa la selección dentro de una carpeta más amplia. En **Detalles** puedes consultar la ubicación, ir al Explorador y ver el fragmento que contiene el enlace en HTML, CSS, Markdown y plantillas compatibles. Los fragmentos son locales y se omiten en las exportaciones.

**Revisar proyecto** analiza únicamente el árbol de la carpeta elegida. En **Contenido**, pulsa **Sin referencias** para mostrar los archivos sin enlaces internos detectados. Pueden ser puntos de entrada o tener usuarios externos. Selecciona uno y pulsa **Analizar este archivo** para revisar sus vínculos dentro del ámbito. El botón de inicio conserva hasta ocho análisis en memoria hasta que cierres la ventana.

![Mapa interactivo de las seis referencias de ejemplo](docs/grafo.png)

## Revisar espacio, copias y cambios

- **Espacio** ordena los archivos de la carpeta de búsqueda por tamaño lógico. Pulsa una categoría para filtrarla. **Sin referencias** incluye también documentos principales y archivos con usos que los lectores no reconocen.
- **Duplicados** solo compara contenido cuando se abre esta vista. Descarta tamaños diferentes y, a partir de 2 MiB, usa dos muestras de 32 KiB para descartar diferencias rápidamente. Las coincidencias se confirman con SHA-256 completo y comparación byte a byte. Se omiten archivos vacíos, enlaces físicos detectados y archivos que cambian durante la verificación.
- **En uso** indica que se encontró al menos una referencia. Si el grupo no tiene referencias, **Conservar** propone una copia de referencia usando la ruta más corta y el orden alfabético para desempatar. **Revisar** cuenta únicamente las copias adicionales sin referencias detectadas. El tamaño mostrado no garantiza espacio recuperable. La aplicación no borra archivos.
- **Cambios** compara los dos últimos análisis completados de la misma selección y carpeta. Pulsa **F5** para actualizar. Se comparan rutas, tamaño y fecha de modificación, además de los pares de origen y destino rotos. Un cambio de nombre aparece como una ruta nueva y otra que deja de verse. Perder acceso también puede hacer que desaparezca una ruta. Los cambios con idénticos tamaño y fecha pueden pasar inadvertidos.
- Selecciona varias filas con **Ctrl** o **Mayús** y copia sus rutas con **Ctrl+C**. El inspector admite miniaturas locales de PNG, JPEG, BMP y GIF de hasta 12 MiB y 24 megapíxeles.

![Espacio por categoría y vista previa de imagen](docs/espacio.png)

## Llevarse una selección en ZIP

Desde **Recursos → ZIP del archivo** se empaqueta el archivo analizado con sus dependencias locales. En otras listas, selecciona las filas y pulsa **Crear ZIP**. Puedes usar **Ctrl+Mayús+Z** o buscar la acción con **Ctrl+K**.

La vista previa permite desmarcar archivos. Sigue las dependencias detectadas dentro de la carpeta de búsqueda, evita ciclos, conserva las rutas relativas e indica los enlaces ausentes y externos. El ZIP se guarda con un nombre nuevo. Si el tamaño o la fecha de un archivo cambia desde el análisis, la creación se interrumpe.

![Vista previa de los documentos y recursos de un ZIP](docs/paquete.png)

Los enlaces absolutos no se reescriben. Las dependencias dinámicas o de formatos sin lector pueden faltar. Se excluyen ciertos nombres sensibles habituales como `.env`, claves privadas conocidas, archivos ocultos, de sistema y cifrados. **Revisa el contenido antes de compartirlo**. El ZIP no tiene contraseña y el filtro no detecta secretos dentro de documentos.

## Instalación y uso

- El MSI instala para el usuario actual, crea un acceso en Inicio y registra **Analizar con CanIDelete** para archivos y carpetas. En Windows 11 puede aparecer dentro de **Mostrar más opciones**. El comando selecciona el elemento y espera a que revises la ubicación. Para quitarlo, desinstala CanIDelete desde Aplicaciones instaladas.
- El ZIP portátil incluye el ejecutable y sus avisos de licencia. Extrae el ZIP y abre CanIDelete.exe. No añade comandos al Explorador.
- Ambos paquetes incluyen .NET 10 para Windows x64. No están firmados. Windows puede mostrar una advertencia de editor desconocido. Si recompilas para distribuir, firma la aplicación y el MSI con tu propio certificado.
- El botón **Probar ejemplo** crea catorce archivos temporales. Debes ver seis enlaces a marca.svg y un enlace roto a anexo.txt. En **Mapa**, pulsa Guía.md para ver ambos destinos.

## Recuperar un enlace roto

![Vista previa de la reconexión del anexo de la guía](docs/reconectar.png)

1. Pulsa **Probar ejemplo → Enlaces rotos → Reconectar**. Verás dos archivos de la carpeta Documentos.
2. Compara el nombre y la ubicación. Se muestran hasta ocho sugerencias, priorizando coincidencias de nombre, carpetas finales comunes y proximidad al origen. Una coincidencia no demuestra que el contenido sea el que buscas. Si conoces la ruta, pulsa **Elegir otro archivo**.
3. **Copiar ruta** funciona para cualquier formato. **Crear copia corregida** está disponible en UTF-8 para 16 extensiones de Markdown (.md, .markdown, .mdown, .mdx, .qmd, .rmd), HTML y plantillas (.htm, .html, .xhtml, .vue, .svelte, .astro) y estilos (.css, .scss, .sass, .less). Actualiza las referencias reconocidas al destino seleccionado en una copia junto al documento de origen. No se sobrescriben archivos. Se conservan el BOM de UTF-8, los saltos de línea y las consultas o fragmentos habituales. Si ya existe el nombre previsto, se busca una variante numerada antes de mostrar el plan.
4. El asistente rechaza cambios del original entre la vista previa y la escritura, enlaces solapados y HTML con una base declarada. Las expresiones para localizar enlaces no son un analizador completo del lenguaje. Pueden reconocer ejemplos de código o comentarios. Revisa la copia antes de usarla. Si hay varios enlaces al mismo destino, se muestra el primero y el número total.
5. Vuelve a analizar para incluir la nueva copia. El documento original seguirá figurando en **Enlaces rotos** porque se conserva intacto. En otros formatos puedes utilizar la ruta copiada en el editor del proyecto.

## Análisis repetido

**Caché** conserva referencias en memoria durante la sesión de la ventana. Se vuelve a recorrer el ámbito y se comprueba el estado actual de los destinos. Se compara el tamaño y las marcas de creación, escritura y cambio del archivo de origen. Si no se obtiene la información necesaria, se vuelve a leer. La caché tiene límites por documento y por ventana. Desmarca la opción antes de analizar para vaciarla y forzar la lectura completa si un sincronizador o una restauración ha preservado las marcas de tiempo. No se guarda una base de datos en disco. El índice de sugerencias no se exporta.

## Un análisis real

1. Selecciona o arrastra un archivo o carpeta local. También se admite una ruta como primer argumento. Para analizar y abrir directamente el grafo, ejecuta `CanIDelete.exe --graph "C:\Sitio\styles.css" "C:\Sitio"`. El segundo directorio es opcional. Los nombres duplicados se distinguen por su carpeta.
2. Revisa **Dónde buscar**. Por defecto se inspecciona la carpeta superior, incluidas las subcarpetas. Elige un ámbito que cubra los documentos relacionados. El propio elemento también se lee para predecir el efecto de un traslado en sus enlaces salientes, incluso si está fuera del ámbito.
3. Pulsa **Analizar**. Se puede cancelar entre archivos y en puntos de lectura. Un archivo grande puede tardar en responder.
4. **Referencias** enumera los enlaces al elemento desde otros archivos. Si hay usuarios indirectos, pulsa **Ver indirectos** para ver qué archivo intermedio los conecta. Los indirectos no se suman a los enlaces que se perderían. **Recursos** muestra los recursos usados desde la selección. En una carpeta, **Contenido** ordena los elementos por cantidad de documentos externos que los usan. **Enlaces rotos** abarca toda la búsqueda. **Avisos** y **Cobertura** explican las limitaciones encontradas.
5. **Mapa** muestra los vecinos de la selección. Las flechas apuntan desde el origen al destino. Pulsa un nodo para centrarlo. Usa las flechas para recorrer el historial, los botones de zoom y **Inicio** para volver. Se muestran diez vecinos por lado en cada página. Las carpetas agrupan los enlaces que atraviesan su límite.
6. **Simular** permite ensayar una eliminación, un cambio de nombre o un traslado. Para renombrar, escribe un nombre disponible en la misma carpeta y conserva la extensión del archivo. El traslado presupone que se conserva el nombre. Las rutas relativas se vuelven a calcular desde el nuevo origen. Si alguna forma de enlazar el mismo par de archivos dejaría de apuntar al destino previsto, el par queda en riesgo. Se excluyen enlaces ya rotos. No se predicen reparaciones automáticas que puedan hacer otras aplicaciones. No se modifica ningún proyecto.
7. En **Exportar** puedes guardar una imagen PNG con recuentos sin nombres ni rutas para compartir. Las opciones HTML y JSON incluyen rutas, referencias, avisos, espacio por categoría, duplicados verificados y cambios si los hay, además de la última simulación realizada. Son informes privados. Revísalos antes de compartirlos. No se sobrescriben archivos.

Usa Ctrl+Mayús+O para revisar un proyecto, Ctrl+I para alternar los detalles, Ctrl+C para copiar la ruta de una fila y Entrar para verla en el mapa. Puedes usar Ctrl+O para abrir un archivo, F5 para analizar de nuevo, Ctrl+F para filtrar, Ctrl+1 a Ctrl+9 para cambiar de vista, Alt+izquierda o derecha para recorrer el historial del grafo, Esc para cancelar y F1 para consultar la ayuda.

El análisis se ejecuta en el equipo. Usa rutas locales de confianza. Se omiten rutas de red explícitas y enlaces web. Se evitan puntos de reanálisis y archivos marcados sin conexión. El tema se guarda en %LOCALAPPDATA%\CanIDelete\theme.txt. Las animaciones respetan la opción de animación del sistema.

## Alcance y límites

Consulta el [catálogo](docs/formatos.md) para ver los 69 grupos de lectores. Esta tabla resume algunos límites adicionales.

| Formato | Lectura |
|---|---|
| .lnk | Lectura pasiva de LinkInfo local o de la ruta relativa en StringData. No se ejecutan accesos directos, no se interpretan las listas IDList y no se expanden variables. Hasta 4 MiB. |
| .docx, .xlsx, .pptx | Relaciones externas de .rels. No cubre todas las fórmulas o macros. Límite de 512 MiB por contenedor y 8 MiB de relaciones. |
| .md, .htm, .html, .css | Patrones de enlaces habituales, hasta 8 MiB de texto. No ejecuta scripts ni interpreta bases HTML, rutas de servidor o todo el lenguaje Markdown. |
| .svg | Atributos href, xlink:href y url() en atributos. Se omiten los fragmentos internos y no se admiten DTD. |
| .blend | Lectura parcial de rutas de recursos en bloques de identificación, como imágenes, bibliotecas o audio. Cabeceras clásicas little-endian y versión 01, sin compresión, gzip o Zstandard. Límite de 1 GiB descomprimido. Puede contar rutas antiguas de recursos empaquetados y omitir secuencias, UDIM u otros campos. |
| .prproj | XML plano o gzip hasta 64 MiB descomprimidos. Detección parcial de elementos de ruta. Rutas alternativas, proxies y cachés pueden producir avisos que requieren revisión. |
| .psd, .psb | Detección parcial de rutas de descriptores de objetos vinculados lnkE y metadatos XMP filePath. Hasta 64 MiB para los metadatos examinados. Puede haber referencias históricas. No se inspeccionan píxeles. |

Se comparan rutas sin distinguir mayúsculas. La vista indirecta sigue los enlaces verificados por el camino más corto y elimina los ciclos. Los proyectos creativos usan detección heurística y pueden producir falsos positivos y negativos. Las rutas dinámicas, alias, permisos, vínculos ocultos y archivos fuera del ámbito pueden cambiar el resultado. Repite el análisis si cambian los archivos.

## Desarrollo

Windows x64, .NET SDK 10 y PowerShell 7.4 o posterior. Desde la raíz del proyecto ejecuta

```powershell
dotnet run --project CanIDelete.csproj
dotnet run --project CanIDelete.csproj -- --demo
dotnet run --project Tests -c Release
dotnet run --project Tests -c Release -- --benchmark
./Packaging/Build.ps1
```

Para ejecutar las pruebas opcionales con seis documentos públicos de [Apache POI](https://github.com/apache/poi/tree/081f4e6a1cde9da263685dc973002e6656845598/test-data) y cinco modelos de [Assimp](https://github.com/assimp/assimp/tree/e25729f2a0d3ba1678c01493c32ec0a22de460f1/test/models), ejecuta `./Tests/FetchCompatibilitySamples.ps1` antes de las pruebas. Se comprueban las huellas SHA-256 y se guardan las muestras solo en obj/FormatSamples08.

Las pruebas crean datos sintéticos temporales y capturas WPF en la raíz. Para repetir las comprobaciones con ejemplos públicos de Premiere, PSD y PSB ejecuta `./Tests/FetchSamples.ps1` antes de las pruebas. El script descarga seis archivos de [psd-tools](https://github.com/psd-tools/psd-tools/tree/a1525d4730bef6cdd4abbe210c6043966f64f7ae/tests/psd_files), [ag-psd](https://github.com/Agamnentzar/ag-psd/tree/bb2d86a1cf270a54dd866106ce80869513685d51/test/read/linked-layers) y [prproj-rs](https://github.com/supercuts/prproj-rs/tree/e5fc5e59e9d838f4a8439603e23b574407d36306/test_files) con revisiones y hashes fijados. Las muestras se guardan en obj/AdobeSamples. No forman parte de la distribución.

Para incluir la comprobación adicional de dos proyectos de Blender ejecuta el generador con Blender 5.3 antes de las pruebas. Escribe solo muestras de prueba en obj/blendtest.

```powershell
& 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe' -b --factory-startup --disable-autoexec --python Tests/BlenderFixture.py
```

El script de empaquetado usa WiX 5.0.2 local y genera el MSI y el ZIP en dist. Los recursos necesarios para compilar se descargan de NuGet. El script genera SHA256SUMS.txt para comprobar la integridad de los paquetes con `Get-FileHash`. Para firmar una compilación propia, admite los parámetros opcionales `-SigningThumbprint` y `-TimestampServer`, con certificado de firma instalado en el almacén personal del usuario. La aplicación usa ZstdSharp.Port para descomprimir archivos Blender y PdfPig 0.1.16 para leer anotaciones de PDF. La licencia Apache 2.0 se incluye en Packaging/Apache-2.0.txt. Se incluyen avisos en NOTICE.txt en ambos paquetes.

## Organización

- Engine/Scanner.cs recorre el ámbito, clasifica referencias y simula cambios.
- Engine/FormatCatalog.cs contiene la lista de extensiones. Los lectores de Engine extraen rutas locales sin abrir los proyectos en sus aplicaciones.
- Engine/Inventory.cs agrupa la cobertura y las dependencias. Engine/ReportWriter.cs guarda los informes HTML y JSON.
- MainWindow.xaml, MainWindow.xaml.cs, Views.cs y Graph.cs implementan la interfaz WPF.
- Packaging/CanIDelete.wxs declara los componentes del instalador y sus entradas de Explorador por usuario.

Licencia Apache 2.0. Consulta [LICENSE](LICENSE) y [NOTICE](NOTICE).
