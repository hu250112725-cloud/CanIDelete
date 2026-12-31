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
    static void Main()
    {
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
        FormatsTest.Run(Check); ReleaseChecks.Run(Check); var app = new App();
        var win = new MainWindow(false);
        win.Width = 1160; win.Height = 766;
        win.ShowInTaskbar = false;
        win.Left = -9000; win.Top = -9000;
        win.Show(); SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(win.Dispatcher));
        void Snapshot(string path)
        {
            var settle = System.Diagnostics.Stopwatch.StartNew(); while (settle.ElapsedMilliseconds < 440) { win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); Thread.Sleep(12); }
            win.UpdateLayout();
            var image = new RenderTargetBitmap((int)win.ActualWidth, (int)win.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(win);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create(path);
            encoder.Save(file);
        }
        Snapshot("inicio.png");
        ((Button)win.FindName("Demo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (((Button)win.FindName("Demo")).IsEnabled == false && timer.ElapsedMilliseconds < 8000)
        {
            win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Thread.Sleep(10);
        }
        Check(((ListBox)win.FindName("Rows")).Items.Count == 3, "demo integrada en WPF");
        Snapshot("ejemplo.png");
        var query = (TextBox)win.FindName("Search");
        query.Text = "GUÍA";
        Check(((ListBox)win.FindName("Rows")).Items.Count == 1, "filtro de resultados sin distinción de mayúsculas");
        query.Clear();
        Check(((ListBox)win.FindName("Rows")).Items.Count == 3, "limpiar filtro");
        void Click(string name) => ((Button)win.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click("Tab1");
        Check(((ListBox)win.FindName("Rows")).Items.Count == 1, "enlace roto de la demo");
        Click("Tab2");
        var plot = (Canvas)win.FindName("Plot");
        Check(plot.Children.OfType<Button>().Count() == 4, "grafo de entrada");
        Click("Theme");
        Snapshot("grafo.png");
        plot.Children.OfType<Button>().First(b => b.ToolTip.ToString().EndsWith("Guía.md")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(plot.Children.OfType<Button>().Count() == 3, "navegación hasta nodo con destino roto");
        Snapshot("grafo-nodo.png");
        Click("Tab3");
        Check(((ListBox)win.FindName("Rows")).Items.Count == 3, "simulación de eliminación desde UI");
        Snapshot("simular.png");
        Click("Theme");
        win.Close();
    }
}
