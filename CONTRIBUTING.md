# Contribuir a CanIDelete

Antes de proponer un lector, abre una incidencia con el formato y una situación concreta. No incluyas documentos privados, capturas con nombres reales, rutas absolutas ni informes JSON sin revisar.

Crea una rama, añade pruebas de detección y de exclusión y ejecuta `dotnet run --project Tests -c Release` en Windows. Consulta [Desarrollo](README.md#desarrollo) para las muestras opcionales y el empaquetado.

Los lectores deben trabajar sin ejecutar los proyectos, resolver destinos externos o modificar archivos. Declara sus límites en el README. Si falla el análisis, devuelve un error legible para que aparezca en Avisos. Comprueba que la interfaz sea legible en los dos temas.

Para reproducir un fallo indica la versión de la app, el formato de origen, la estructura de carpetas de ejemplo y los resultados esperado y observado. Si el cambio afecta a la interfaz, usa «Probar ejemplo» para las capturas.
