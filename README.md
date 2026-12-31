# CanIDelete 0.3.0

Inspector de dependencias para Windows x64. Averigua qué documentos apuntan a un archivo o carpeta y estima qué pasaría si lo borrases o movieses. El análisis y la simulación son de solo lectura. **Que no se detecten enlaces no garantiza que sea seguro borrar.**

[Descargar para Windows x64](https://github.com/hu250112725-cloud/CanIDelete/releases/latest) · [Pruebas en Windows](https://github.com/hu250112725-cloud/CanIDelete/actions/workflows/windows.yml) · [Licencia MIT](LICENSE)

![La guía depende de un logotipo disponible y apunta a un PDF que falta](docs/grafo.png)

## Instalación y uso

- El MSI instala para el usuario actual, crea un acceso en Inicio y registra **Analizar con CanIDelete** para archivos y carpetas. En Windows 11 puede aparecer dentro de **Mostrar más opciones**. El comando selecciona el elemento y espera a que revises la ubicación. Para quitarlo, desinstala CanIDelete desde Aplicaciones instaladas.
- El ZIP portátil incluye el ejecutable y sus avisos de licencia. Extrae el ZIP y abre CanIDelete.exe. No añade comandos al Explorador.
- Ambos paquetes incluyen .NET 10 para Windows x64. No están firmados. Windows puede mostrar una advertencia de editor desconocido. Si recompilas para distribuir, firma la aplicación y el MSI con tu propio certificado.
- El botón **Probar ejemplo** crea cuatro archivos temporales. Debes ver tres enlaces a marca.svg y un enlace roto a anexo.pdf. En **Grafo**, pulsa Guía.md para ver ambos destinos.

## Un análisis real

1. Selecciona o arrastra un archivo o carpeta local. También se admite una ruta como primer argumento.
2. Revisa **Dónde buscar**. Por defecto se inspecciona la carpeta superior, incluidas las subcarpetas. Elige un ámbito que cubra los documentos relacionados. El propio elemento también se lee para predecir el efecto de un traslado en sus enlaces salientes, incluso si está fuera del ámbito.
3. Pulsa **Analizar referencias**. Se puede cancelar entre archivos y en puntos de lectura. Un archivo grande puede tardar en responder.
4. **Enlaces** enumera los documentos externos que apuntan al elemento. **Rotos** muestra destinos locales ausentes en todo el análisis. **Avisos** identifica errores de lectura y destinos no verificables. Usa el filtro por nombre, extensión o ruta. **Ver cobertura** muestra los formatos omitidos y cuántos archivos se leyeron parcialmente.
5. **Grafo** muestra los vecinos de la selección. Las flechas apuntan desde el origen al destino. Pulsa un nodo para centrarlo, usa los botones de zoom y vuelve a **Inicio**. Se dibujan hasta 60 vecinos por lado. Las carpetas agrupan los enlaces que atraviesan su límite.
6. **Simular** permite elegir eliminación o una carpeta de destino. El traslado presupone que se conserva el nombre. Las rutas relativas se vuelven a calcular desde el nuevo origen. Si alguna forma de enlazar el mismo par de archivos dejaría de apuntar al destino previsto, el par queda en riesgo. Se excluyen enlaces ya rotos. No se predicen reparaciones automáticas que puedan hacer otras aplicaciones. No se modifica ningún proyecto.
7. **Exportar** guarda un JSON nuevo con las rutas, referencias, avisos y la última simulación realizada. Contiene información privada. Revísalo antes de compartirlo. No se sobrescriben informes existentes.

El análisis se ejecuta en el equipo. Usa rutas locales de confianza. Se omiten rutas de red explícitas y enlaces web. Se evitan puntos de reanálisis y archivos marcados sin conexión. El tema se guarda en %LOCALAPPDATA%\CanIDelete\theme.txt. Las animaciones respetan la opción de animación del sistema.

## Alcance y límites

| Formato | Lectura |
|---|---|
| .lnk | Lectura pasiva de LinkInfo local o de la ruta relativa en StringData. No se ejecutan accesos directos, no se interpretan las listas IDList y no se expanden variables. Hasta 4 MiB. |
| .docx, .xlsx, .pptx | Relaciones externas de .rels. No cubre todas las fórmulas o macros. Límite de 512 MiB por contenedor y 8 MiB de relaciones. |
| .md, .htm, .html, .css | Patrones de enlaces habituales, hasta 8 MiB de texto. No ejecuta scripts ni interpreta bases HTML, rutas de servidor o todo el lenguaje Markdown. |
| .svg | Atributos href, xlink:href y url() en atributos. Se omiten los fragmentos internos y no se admiten DTD. |
| .blend | Lectura parcial de rutas de recursos en bloques de identificación, como imágenes, bibliotecas o audio. Cabeceras clásicas little-endian y versión 01, sin compresión, gzip o Zstandard. Límite de 1 GiB descomprimido. Puede contar rutas antiguas de recursos empaquetados y omitir secuencias, UDIM u otros campos. |
| .prproj | XML plano o gzip hasta 64 MiB descomprimidos. Detección parcial de elementos de ruta. Rutas alternativas, proxies y cachés pueden producir avisos que requieren revisión. |
| .psd, .psb | Detección parcial de rutas de descriptores de objetos vinculados lnkE y metadatos XMP filePath. Hasta 64 MiB para los metadatos examinados. Puede haber referencias históricas. No se inspeccionan píxeles. |

Solo se comparan rutas directas, sin distinguir mayúsculas. Los proyectos creativos usan detección heurística y pueden producir falsos positivos y negativos. Las rutas dinámicas, alias, permisos, vínculos ocultos y archivos fuera del ámbito pueden cambiar el resultado. Repite el análisis si cambian los archivos.

## Desarrollo

Windows x64, .NET SDK 10 y PowerShell 7.4 o posterior. Desde la raíz del proyecto ejecuta

```powershell
dotnet run --project CanIDelete.csproj
dotnet run --project Tests -c Release
./Packaging/Build.ps1
```

Las pruebas crean datos sintéticos temporales y capturas WPF en la raíz. Para repetir las comprobaciones con ejemplos públicos de Premiere, PSD y PSB ejecuta `./Tests/FetchSamples.ps1` antes de las pruebas. El script descarga seis archivos de [psd-tools](https://github.com/psd-tools/psd-tools/tree/a1525d4730bef6cdd4abbe210c6043966f64f7ae/tests/psd_files), [ag-psd](https://github.com/Agamnentzar/ag-psd/tree/bb2d86a1cf270a54dd866106ce80869513685d51/test/read/linked-layers) y [prproj-rs](https://github.com/supercuts/prproj-rs/tree/e5fc5e59e9d838f4a8439603e23b574407d36306/test_files) con revisiones y hashes fijados. Las muestras se guardan en obj/AdobeSamples. No forman parte de la distribución.

Para incluir la comprobación adicional de dos proyectos de Blender ejecuta el generador con Blender 5.3 antes de las pruebas. Escribe solo muestras de prueba en obj/blendtest.

```powershell
& 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe' -b --factory-startup --disable-autoexec --python Tests/BlenderFixture.py
```

El script de empaquetado usa WiX 5.0.2 local y genera el MSI y el ZIP en dist. Los recursos necesarios para compilar se descargan de NuGet. El script genera SHA256SUMS.txt para comprobar la integridad de los paquetes con `Get-FileHash`. Para firmar una compilación propia, admite los parámetros opcionales `-SigningThumbprint` y `-TimestampServer`, con certificado de firma instalado en el almacén personal del usuario. La aplicación usa ZstdSharp.Port para descomprimir archivos Blender. Se incluyen avisos en NOTICE.txt en ambos paquetes.

## Organización

- Engine/Scanner.cs recorre el ámbito, clasifica referencias y simula cambios.
- Engine/Formats.cs, Blender.cs, Photoshop.cs, Premiere.cs y Shortcut.cs extraen destinos sin abrir los proyectos en sus aplicaciones.
- MainWindow.xaml, MainWindow.xaml.cs, Views.cs y Graph.cs implementan la interfaz WPF.
- Packaging/CanIDelete.wxs declara los componentes del instalador y sus entradas de Explorador por usuario.

Licencia MIT. Consulta LICENSE.
