using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using CanIDelete;
class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Contains("--compatibility")) { CompatibilityChecks.Run((ok,name) => { if (!ok) throw new Exception(name); Console.WriteLine("OK " + name); }); return; }
        if (args.Contains("--benchmark")) { CacheBenchmark.Run(); return; }
        if (args.Length >= 2 && args[0] == "--graph")
        {
            CaptureGraph();
            return;
        }
        string dir = Directory.CreateTempSubdirectory("CanIDelete-test-").FullName;
        string p(string name) => Path.Combine(dir, name);
        void Check(bool ok, string test)
        {
            if (!ok) throw new Exception(test);
            Console.WriteLine("OK " + test);
        }
        Directory.CreateDirectory(p("media"));
        string target = p(@"media\mi foto.jpg");
        File.WriteAllText(target, "prueba");
        File.WriteAllText(p("index.html"), "<img src='media/mi foto.jpg?v=1'><a href=\"media/mi%20foto.jpg#ref\">");
        File.WriteAllText(p("intro.md"), "![foto](<media/mi foto.jpg>)");
        File.WriteAllText(p("main.css"), "a{background:url('media/mi foto.jpg')}");
        File.WriteAllText(p("no.md"), "[otro](media2/image.png) [url](https://example.org/media/mi%20foto.jpg)");
        File.WriteAllText(p(@"media\interno.md"), "[x](mi%20foto.jpg)");
        foreach (var ext in new[] { "xlsx", "docx", "pptx" })
        {
            using var zip = ZipFile.Open(p("test." + ext), ZipArchiveMode.Create);
            using var sw = new StreamWriter(zip.CreateEntry("word/_rels/document.xml.rels").Open());
            sw.Write("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship TargetMode=\"External\" Target=\"media/mi%20foto.jpg\" /></Relationships>");
        }
        File.WriteAllText(p("corrupto.xlsx"), "xxx");
        using (var stream = File.Create(p("grande.html"))) stream.SetLength(8388609);
        dynamic ws = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic shortcut = ws.CreateShortcut(p("foto.lnk"));
        shortcut.TargetPath = target;
        shortcut.Save();
        Report r = Scanner.Run(target, dir, default);
        foreach (var i in r.Warnings) Console.WriteLine(i);
        Check(r.Matches.Count == 8, "8 fuentes únicas, rutas con espacios, Office, acceso directo y deduplicación");
        Check(r.Warnings.Count == 2, "archivo dañado y límite de tamaño");
        Check(Scanner.Run(p("media"), dir, default).Matches.Count == 7, "carpeta, exclusión interna, nombre similar y URL remota");
        Check(File.ReadAllText(target) == "prueba", "objetivo intacto");
        try { Scanner.Run(target, dir, new CancellationToken(true)); throw new Exception("cancelación"); }
        catch (OperationCanceledException) { Check(true, "cancelación"); }
        RepairChecks.Run(Check); FormatsTest.Run(Check); ReleaseChecks.Run(Check); SupportChecks.Run(Check); CatalogChecks.Run(Check);
        StorageChecks.Run(Check);
        CompatibilityChecks.Run(Check);
        CompatibilityEdges.Run(Check);
        var app = new App();
        var win = new MainWindow(false);
        win.Width = 1160; win.Height = 766;
        win.ShowInTaskbar = false;
        win.Left = -9000; win.Top = -9000;
        win.Show(); SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(win.Dispatcher));
        void Snapshot(string path, Window capture = null)
        {
            capture ??= win;
            var settle = System.Diagnostics.Stopwatch.StartNew(); while (settle.ElapsedMilliseconds < 440) { win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); Thread.Sleep(12); }
            win.UpdateLayout();
            var image = new RenderTargetBitmap((int)capture.ActualWidth, (int)capture.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(capture);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(path);
            encoder.Save(file);
        }
        Snapshot("inicio.png");
        var catalog = new CatalogWindow(win) { ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = -9000 };
        catalog.Show();
        Snapshot("obj/catalog.png", catalog);
        ((TextBox)catalog.FindName("Query")).Text = ".CSProj";
        Check(((ListBox)catalog.FindName("Groups")).Items.Count == 1, "búsqueda del catálogo de compatibilidad");
        var lookup = (TextBox)catalog.FindName("Query");
        lookup.Text = "portada.doc";
        Check(((ListBox)catalog.FindName("Groups")).Items.Count == 1, "búsqueda exacta por nombre con extensión");
        lookup.Text = "Dockerfile";
        Check(((ListBox)catalog.FindName("Groups")).Items.Count == 1, "búsqueda por nombre especial");
        void Press(string id) => ((Button)catalog.FindName(id)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        lookup.Text = ".lumen";
        Press("ToggleProfiles");
        Press("AssignReader");
        Check(win.profiles.GetValueOrDefault(".lumen") == ".json", "asignar un lector personalizado en WPF");
        Snapshot("obj/custom08.png",catalog);
        Press("RemoveReader");
        Check(win.profiles.Count == 0,"quitar lector personalizado en WPF");
        catalog.Close();
        ((Button)win.FindName("Demo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (((Button)win.FindName("Demo")).IsEnabled == false && timer.ElapsedMilliseconds < 20000)
        {
            win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Thread.Sleep(10);
        }
        Check(((ListBox)win.FindName("Rows")).Items.Count == 6, "demo integrada en WPF");
        Snapshot("ejemplo.png");
        timer.Restart();
        while (((StackPanel)win.FindName("Evidence")).Visibility != Visibility.Visible && timer.ElapsedMilliseconds < 10000)
        {
            win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Thread.Sleep(10);
        }
        Check(((TextBlock)win.FindName("EvidenceTitle")).Text.Contains("Línea 2"), "inspector con línea de evidencia del componente");
        var rows = (ListBox)win.FindName("Rows");
        var demo = Path.GetDirectoryName(Path.GetDirectoryName(((Entry)rows.Items[0]).Source))!;
        var demoReport = Scanner.Run(Path.Combine(demo,"marca.svg"), demo, default);
        var shot = Path.Combine(demo,"share.png");
        ShareImage.Save(shot,demoReport);
        File.Copy(shot, "obj/share06.png", true);
        var decoder = BitmapDecoder.Create(new Uri(shot), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Check(decoder.Frames[0].PixelWidth == 1200 && decoder.Frames[0].PixelHeight == 675, "resumen PNG sin rutas");
        try { ShareImage.Save(shot,demoReport); throw new Exception("Imagen sobrescrita"); }
        catch (IOException) { Check(true,"imagen protegida contra sobrescritura"); }
        var audit = Scanner.Run(demo,demo,default);
        Check(audit.IsAudit && audit.Contents.Count == 15 && audit.Contents[0].Uses == 6 &&
              audit.Unlinked == 12 && audit.Broken.Count == 1, "auditoría interna del proyecto, usos y recursos sin referencias");
        void ActionButton(string name) => ((Button)win.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ActionButton("ViewDetail");
        Check(!((Border)win.FindName("Details")).IsVisible, "ocultar detalles");
        ActionButton("ViewDetail");
        ActionButton("SortName");
        Check(((Entry)rows.Items[0]).Title == "Portada.html", "ordenación descendente por nombre");
        ActionButton("SortName");
        var query = (TextBox)win.FindName("Search");
        query.Text = "GUÍA";
        Check(((ListBox)win.FindName("Rows")).Items.Count == 1, "filtro de resultados sin distinción de mayúsculas");
        query.Clear();
        Check(((ListBox)win.FindName("Rows")).Items.Count == 6, "limpiar filtro");
        void Click(string name) => ((Button)win.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void WaitFor(Func<bool> condition)
        {
            timer.Restart();
            while (!condition() && timer.ElapsedMilliseconds < 12000)
            {
                win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Thread.Sleep(12);
            }
        }
        Click("Tab8");
        Check(rows.Items.Count == 14 && ((Entry)rows.Items[0]).Kind == "PNG", "espacio ordenado por tamaño");
        WaitFor(() => ((Image)win.FindName("Miniature")).Source != null);
        Check(((Image)win.FindName("Miniature")).IsVisible, "miniatura local");
        Snapshot("obj/espacio07.png");
        Click("StorageAction");
        Check(rows.Items.Count == 11, "filtro de espacio sin referencias");
        Click("StorageAction");
        var legend = (WrapPanel)win.FindName("SizeFilters");
        ((Button)legend.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(rows.Items.Count == 5, "filtro interactivo de imágenes");
        Click("Tab9");
        WaitFor(() => ((ProgressBar)win.FindName("CopyProgress")).Visibility == Visibility.Collapsed);
        Check(rows.Items.Count == 5 && rows.Items.Cast<Entry>().Count(i => i.BadgeText == "En uso") == 2, "duplicados ordenados por grupo y uso");
        Snapshot("obj/duplicados07.png");
        Click("StorageAction");
        Check(rows.Items.Count == 3 && rows.Items.Cast<Entry>().All(i => i.BadgeText == "Revisar"), "mostrar solo copias para revisión");
        rows.SelectAll();
        Check(((TextBlock)win.FindName("DetailsName")).Text.Contains("3 rutas") && ((Button)win.FindName("PackButton")).IsEnabled, "selección múltiple y paquete");
        Click("StorageAction");
        Click("Theme");
        Snapshot("obj/dark07.png");
        Click("Theme");
        var plan = PackPlan.Build(demoReport, [Path.Combine(demo,"Portada.html")]);
        var packWindow = new PackWindow(win,plan) { ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = -9000 };
        packWindow.Show();
        Snapshot("obj/pack07.png", packWindow);
        Check(((ListBox)packWindow.FindName("Files")).Items.Count == 3, "vista previa ZIP con selección y dos dependencias");
        ((Button)packWindow.FindName("Toggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!((Button)packWindow.FindName("SaveButton")).IsEnabled, "impedir guardar un ZIP vacío");
        packWindow.Close();
        Click("Tab10");
        Check(rows.Items.Count == 0 && ((TextBlock)win.FindName("StorageTitle")).Text.Contains("Primer"), "primer análisis antes de comparar");
        Click("Tab5");
        Check(((Button)win.FindName("PackButton")).IsEnabled && ((Button)win.FindName("PackButton")).Content.ToString().Contains("del archivo"),
            "empaquetar el archivo analizado aunque no tenga recursos");
        Check(((ListBox)win.FindName("Rows")).Items.Count == 0, "salientes vacíos en la demo");
        query.Text = "no-existe";
        query.Clear();
        Check(((TextBlock)win.FindName("Hint")).Text.Contains("salientes"), "el estado vacío se restaura al limpiar el filtro");
        Click("Omitted");
        Check(((ListBox)win.FindName("Formats")).Items.Count == 9, "cobertura interactiva de nueve formatos en la demo");
        Snapshot("obj/coverage05.png");
        Click("Tab1");
        Check(((ListBox)win.FindName("Rows")).Items.Count == 1, "enlace roto de la demo");
        var brokenRow = (Entry)((ListBox)win.FindName("Rows")).Items[0];
        Button FindAction(DependencyObject obj)
        {
            if (obj is Button btn && btn.Name == "LocateButton") return btn;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(obj); i++)
            {
                var child = FindAction(VisualTreeHelper.GetChild(obj, i));
                if (child != null) return child;
            }
            return null;
        }
        win.UpdateLayout();
        FindAction((ListBox)win.FindName("Rows")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var save = (Button)win.FindName("SaveCopyButton");
        timer.Restart();
        while (!save.IsEnabled && timer.ElapsedMilliseconds < 15000)
        {
            win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Thread.Sleep(15);
        }
        Snapshot("reconectar.png");
        Check(save.IsEnabled && ((StackPanel)win.FindName("Options")).Children.Count == 2, "vista de reconexión con dos candidatos");
        Click("SaveCopyButton");
        Check(!save.IsEnabled && File.Exists(Path.Combine(Path.GetDirectoryName(brokenRow.Source)!, "Guía - revisado.md")), "crear copia desde interfaz");
        Click("ReturnList");
        Click("Tab2");
        var plot = (Canvas)win.FindName("Plot");
        Check(plot.Children.OfType<Button>().Count() == 7, "grafo de entrada");
        Click("FitButton");
        Click("Theme");
        Snapshot("grafo.png");
        plot.Children.OfType<Button>().First(b => b.ToolTip.ToString().EndsWith("Guía.md")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(plot.Children.OfType<Button>().Count() == 3, "navegación hasta nodo con destino roto");
        Snapshot("grafo-nodo.png");
        Click("GraphBack");
        Check(plot.Children.OfType<Button>().Count() == 7, "historial del grafo hacia atrás");
        Click("GraphForward");
        Check(plot.Children.OfType<Button>().Count() == 3, "historial del grafo hacia adelante");
        Click("Tab3");
        Check(((ListBox)win.FindName("Rows")).Items.Count == 6, "simulación de eliminación desde UI");
        Click("RenamePreview");
        ((TextBox)win.FindName("RenameInput")).Text = "nueva-marca.svg";
        Click("TryName");
        Check(((TextBlock)win.FindName("SimInfo")).Text.Contains("nueva-marca.svg") &&
            ((ListBox)win.FindName("Rows")).Items.Cast<Entry>().All(i => i.AtRisk), "simular cambio de nombre en WPF");
        Snapshot("simular.png");
        Click("Theme");
        win.Width = win.MinWidth; win.Height = win.MinHeight;
        Click("Tab0");
        Snapshot("obj/compact06.png");
        Check(((ListBox)win.FindName("Rows")).ActualWidth > 340 && ((Button)win.FindName("Scan")).ActualWidth > 80, "interfaz compacta con tabla y análisis accesibles");
        var demoDir = Path.GetDirectoryName(brokenRow.Source)!;
        for (int n = 0; n < 63; n++) File.WriteAllText(Path.Combine(demoDir, $"test{n}.md"), "[img](marca.svg)");
        File.WriteAllText(Path.Combine(demoDir, "master.md"), "[css](Estilos.css)");
        Click("Scan");
        timer.Restart();
        while (!((Button)win.FindName("Demo")).IsEnabled && timer.ElapsedMilliseconds < 20000)
        {
            win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Thread.Sleep(10);
        }
        Click("Tab10");
        Check(rows.Items.Count == 66 && rows.Items.Cast<Entry>().All(i => i.BadgeText == "Nuevo"), "comparación WPF tras repetir análisis");
        Snapshot("obj/cambios07.png");
        Click("Tab0");
        Click("SwitchDepth");
        Check(((ListBox)win.FindName("Rows")).Items.Count == 1, "cambiar a vista indirecta en WPF");
        Click("Tab2");
        int total = plot.Children.OfType<Button>().Count() - 1;
        int pages = 1;
        while (((Button)win.FindName("NextPage")).IsEnabled && pages < 12)
        {
            Click("NextPage");
            total += plot.Children.OfType<Button>().Count() - 1;
            pages++;
        }
        Check(total == 70 && pages == 7, "paginación del grafo con 70 documentos sin perder referencias");
        Click("PrevPage");
        Check(((TextBlock)win.FindName("PageText")).Text == "6 / 7", "retroceso de página del grafo");
        win.Close();
    }
    // Opt-in local screenshot for manual verification. No input files are copied.
    static void CaptureGraph()
    {
        var app = new App();
        var win = new MainWindow(false) { ShowInTaskbar = false, Left = -9000, Top = -9000, Width = 1190, Height = 805 };
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(win.Dispatcher));
        win.Show();
        var time = System.Diagnostics.Stopwatch.StartNew();
        void Pump(int ms)
        {
            var until = time.ElapsedMilliseconds + ms;
            while (time.ElapsedMilliseconds < until)
            {
                win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Thread.Sleep(12);
            }
        }
        while (((Canvas)win.FindName("Plot")).Children.Count == 0 && time.ElapsedMilliseconds < 15000) Pump(50);
        if (((Canvas)win.FindName("Plot")).Children.Count == 0) throw new Exception("No se completó el grafo.");
        Pump(480);
        win.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(win);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory("obj");
        using var stream = File.Create("obj/local-graph.png");
        encoder.Save(stream);
        win.Close();
    }
}
