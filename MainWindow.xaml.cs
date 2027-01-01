using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Threading;
using System.Threading.Tasks;

namespace CanIDelete;

public partial class App : Application
{
    public App() => InitializeComponent();
}

public partial class MainWindow : Window
{
    bool graphOnStart;
    bool micaActive;
    static string Compact(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home.Length > 0 && Scanner.Inside(path, home) ? "~" + path[home.Length..] : path;
    }
    string target = "", root = "";
    string? demoRoot;
    CancellationTokenSource? current;
    Report? report;
    readonly ScanCache session = new();
    public MainWindow() : this(true) { }
    readonly bool rememberTheme;
    public MainWindow(bool rememberTheme)
    {
        this.rememberTheme = rememberTheme;
        if (rememberTheme) profiles = ReaderProfiles.Load(ProfileFile);
        InitializeComponent();
        if (rememberTheme)
        {
            var work = SystemParameters.WorkArea;
            MinHeight = Math.Min(MinHeight, work.Height);
            MinWidth = Math.Min(MinWidth, work.Width);
            Height = Math.Min(Height, work.Height);
            Width = Math.Min(Width, work.Width);
        }
        if (rememberTheme) try { dark = File.ReadAllText(ThemeFile) == "dark"; } catch (IOException) { } catch (UnauthorizedAccessException) { }
        SourceInitialized += (_, _) =>
        {
            micaActive = NativeChrome.TryApply(this, dark, enableMica: true);
            ApplyBackdropBrush();
        };
        ApplyTheme();
        Closed += (_, _) => { current?.Cancel(); reading?.Cancel(); duplicateJob?.Cancel(); packJob?.Cancel(); };
        var args = Environment.GetCommandLineArgs();
        if (args.Length is 3 or 4 && args[1] == "--graph" && Path.IsPathFullyQualified(args[2]) && Scanner.Probe(args[2]) == true)
        {
            SelectTarget(args[2]);
            if (args.Length == 4) SetRoot(args[3]);
            if (Scan.IsEnabled)
                Loaded += (_, _) => { graphOnStart = true; Start(Scan, new RoutedEventArgs()); };
        }
        else if (args.Length == 2 && args[1] == "--demo")
            Loaded += (_, _) => { requestedTab = 9; Example(this, new RoutedEventArgs()); };
        else if (args.Length > 1 && Path.Exists(args[1])) SelectTarget(args[1]);
        else Loaded += (_, _) => MaybeShowOnboarding();
    }

    void MinimizeWin(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void MaximizeWin(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void CloseWin(object s, RoutedEventArgs e) => Close();
    void WindowStateUpdated(object? sender, EventArgs e)
    {
        bool max = WindowState == WindowState.Maximized;
        ChromeRoot.Margin = max ? new Thickness(7) : new Thickness(0);
        MaxGlyph.Text = max ? "\uE923" : "\uE922";
    }

    void SetDropVisual(bool active)
    {
        if (target != "" || !Empty.IsVisible) return;
        DropZone.SetResourceReference(BackgroundProperty, active ? "Soft" : "Paper");
        DropDashed.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        DropDashed.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Accent");
        if (SystemParameters.ClientAreaAnimation)
        {
            var anim = new DoubleAnimation(active ? 1.015 : 1.0, TimeSpan.FromMilliseconds(140))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            DropScale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            DropScale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }
    }
    void WindowDragEnter(object sender, DragEventArgs e)
    {
        if (current != null) { e.Effects = DragDropEffects.None; return; }
        if (e.Data.GetDataPresent(DataFormats.FileDrop)) SetDropVisual(true);
    }
    void WindowDragLeave(object sender, DragEventArgs e) => SetDropVisual(false);

    void SelectTarget(string path)
    {
        target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        Target.Text = Path.GetFileName(target);
        TargetHelp.Text = Compact(Path.GetDirectoryName(target) ?? target); TargetHelp.ToolTip = target; TargetIcon.Text = Directory.Exists(target) ? "\uE8B7" : "\uE8A5";
        RootButton.IsEnabled = true;
        Target.ToolTip = target;
        SetRoot(Path.GetDirectoryName(target) ?? "");
    }
    void SetRoot(string path)
    {
        CloseRepair();
        root = path;
        ResetWorkspace();
        Summary.ToolTip = null;
        Scope.Text = root == demoRoot ? "Proyecto de ejemplo" : root.Length == 0 ? "Elige otra carpeta para buscar." : Compact(root);
        Scope.ToolTip = root;
        Scan.IsEnabled = target != "" && root != "";
        report = null;
        indirect = false;
        onlyUnlinked = false;
        visibleEntries = [];
        Search.Clear();
        FilterBox.Visibility = Visibility.Collapsed;
        renameTo = moveParent = graphCenter = null;
        RenameBox.Visibility = Visibility.Collapsed;
        graphHistory.Clear(); graphFuture.Clear(); page = 0; zoom = 1;
        Intro.Visibility = Visibility.Visible;
        Formats.ItemsSource = null;
        Formats.Visibility = StatsBox.Visibility = ContextInfo.Visibility = Visibility.Collapsed;
        Timing.Text = "";
        Status(false);
        simulation = null;
        ExportButton.Visibility = GraphFrame.Visibility = GraphTools.Visibility = GraphScroll.Visibility = Simulator.Visibility = Visibility.Collapsed;
        Plot.Children.Clear();
        Headline.Text = "Impacto del cambio";
        Summary.Text = "Inicia el análisis para comprobar los enlaces.";
        Actions.Visibility = Rows.Visibility = Visibility.Collapsed;
        Rows.ItemsSource = null;
        Empty.Visibility = Visibility.Visible;
        Hint.Text = "Listo para analizar";
        Help.Text = "Revisa la ubicación y pulsa «Analizar» para empezar.";
    }
    void Dropped(object sender, DragEventArgs e)
    {
        SetDropVisual(false);
        if (current != null) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length == 1 && Path.Exists(paths[0]))
            SelectTarget(paths[0]);
        else MessageBox.Show(this, "Suelta un solo archivo o carpeta.");
    }
    void PickFile(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog();
        if (d.ShowDialog(this) == true) SelectTarget(d.FileName);
    }
    void PickFolder(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog();
        if (d.ShowDialog(this) == true) SelectTarget(d.FolderName);
    }
    void PickRoot(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog();
        if (d.ShowDialog(this) == true) SetRoot(d.FolderName);
    }
    void Example(object s, RoutedEventArgs e)
    {
        try
        {
            string dir = Directory.CreateTempSubdirectory("CanIDelete-Demo-").FullName;
            string logo = Path.Combine(dir, "marca.svg");
            File.WriteAllText(logo, "<svg xmlns=\"http://www.w3.org/2000/svg\"><circle r=\"20\"/></svg>");
            File.WriteAllText(Path.Combine(dir, "Portada.html"), "<img src=\"marca.svg\"><link href=\"Estilos.css\">");
            File.WriteAllText(Path.Combine(dir, "Guía.md"), "![Marca](./marca.svg) [Anexo](./anexo.txt)");
            File.WriteAllText(Path.Combine(dir, "Estilos.css"), ".portada {\n  background: url('marca.svg');\n}");
            var ui = Directory.CreateDirectory(Path.Combine(dir, "Componentes")).FullName;
            File.WriteAllText(Path.Combine(ui, "Cabecera.vue"), "<template>\n  <img src='../marca.svg' alt='Estudio Lumen'>\n</template>");
            File.WriteAllText(Path.Combine(ui, "Identidad.json"), "{\"logo\":\"../marca.svg\"}");
            var build = Directory.CreateDirectory(Path.Combine(dir, "Herramientas")).FullName;
            File.WriteAllText(Path.Combine(build, "exportar.py"), "from pathlib import Path\nlogo = Path('../marca.svg')\n");
            var library = Directory.CreateDirectory(Path.Combine(dir, "Documentos")).FullName;
            File.WriteAllText(Path.Combine(library, "anexo.txt"), "Anexo de la guía.");
            File.WriteAllText(Path.Combine(library, "anexo (1).txt"), "Otra versión del anexo.");
            var copies = Directory.CreateDirectory(Path.Combine(dir, "Copias")).FullName;
            File.Copy(logo, Path.Combine(copies, "marca anterior.svg"));
            File.Copy(logo, Path.Combine(copies, "logo final.svg"));
            var cover = Path.Combine(dir,"Portada.png");
            DemoCover(cover);
            File.Copy(cover, Path.Combine(copies, "Portada (1).png"));
            File.WriteAllText(Path.Combine(dir, "Presentación.md"), "![Portada](./Portada.png)");
            demoRoot = dir;
            SelectTarget(logo);
            TargetHelp.Text = "Recurso del proyecto de ejemplo";
            Start(s, e);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }
    async void Start(object s, RoutedEventArgs e)
    {
        if (current != null) { current.Cancel(); Scan.Content = "Cancelando…"; return; }
        var previous = report;
        int initialTab = requestedTab ?? (graphOnStart ? 2 : report != null ? currentTab : 0);
        requestedTab = null;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        graphOnStart = false;
        SetRoot(root);
        using var cts = new CancellationTokenSource();
        current = cts;
        var cache = FastScan.IsChecked == true ? session : null;
        if (cache == null) session.Clear();
        FindCopies.IsEnabled = ReviewProject.IsEnabled = RootButton.IsEnabled = Intro.IsEnabled = Demo.IsEnabled = Inputs.IsEnabled = FastScan.IsEnabled = false;
        Scan.Content = "Cancelar";
        Headline.Text = "Buscando referencias…";
        Summary.Text = "Leyendo documentos locales";
        Busy.Visibility = Visibility.Visible;
        Empty.Visibility = Visibility.Collapsed;
        var progress = new Progress<string>(x => { if (current == cts) Summary.Text = x; });
        try
        {
            report = await Task.Run(() =>
            {
                var next = Scanner.Run(target, root, cts.Token, progress, cache, profiles);
                if (previous != null) next.Delta = next.Compare(previous, cts.Token);
                return next;
            });
            cts.Token.ThrowIfCancellationRequested();
            Actions.Visibility = ExportButton.Visibility = Visibility.Visible;
            Overview(report, timer.Elapsed);
            Render(report.IsAudit && initialTab is 0 or 3 ? 7 : initialTab);
        }
        catch (Exception ex)
        {
            if (previous != null && ex is OperationCanceledException)
            {
                report = previous;
                Actions.Visibility = ExportButton.Visibility = Visibility.Visible;
                Overview(previous,timer.Elapsed);
                if (previous.Duplicates != null) Badge9.Text = previous.Duplicates.Groups.Count.ToString("N0");
                Render(initialTab);
                Timing.Text = "Actualización cancelada. Se conserva el análisis anterior.";
                return;
            }
            report = null;
            Status(true);
            Headline.Text = ex is OperationCanceledException ? "Análisis cancelado" : "No se completó el análisis";
            Summary.Text = ex is OperationCanceledException ? "Puedes empezar de nuevo." : ex.Message;
        }
        finally
        {
            current = null;
            Busy.Visibility = Visibility.Collapsed;
            FindCopies.IsEnabled = ReviewProject.IsEnabled = RootButton.IsEnabled = Intro.IsEnabled = Demo.IsEnabled = Inputs.IsEnabled = FastScan.IsEnabled = true;
            Scan.Content = report == null ? "Analizar" : "Volver a analizar";
        }
    }
    void Copy(object s, RoutedEventArgs e)
    {
        try { Clipboard.SetText(((Entry)((Button)s).DataContext).Source); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }
    async void Export(object s, RoutedEventArgs e)
    {
        if (report == null) return;
        var d = new SaveFileDialog
        {
            Title = "Elige un nombre nuevo · solo la imagen PNG omite nombres y rutas",
            FileName = "CanIDelete", Filter = "Resumen sin nombres ni rutas|*.png|Informe completo con rutas|*.html|Datos completos con rutas|*.json",
            AddExtension = true, OverwritePrompt = false
        };
        if (d.ShowDialog(this) != true) return;
        var snapshot = report;
        var scope = root;
        var move = moveParent;
        var name = renameTo;
        var changes = simulation;
        var file = d.FileName;
        string extension = d.FilterIndex switch { 1 => ".png", 2 => ".html", _ => ".json" };
        if (!file.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        { MessageBox.Show(this, "El formato seleccionado requiere la extensión " + extension); return; }
        ExportButton.IsEnabled = false;
        try
        {
            if (extension == ".png") ShareImage.Save(file, snapshot);
            else await Task.Run(() => ReportWriter.Save(file, scope, snapshot, move, changes, name));
            if (report == snapshot) Timing.Text = extension == ".png" ? "Imagen sin rutas guardada" : "Informe guardado";
        }
        catch (IOException ex) { MessageBox.Show(this, "Elige una ruta nueva para el informe.\n" + ex.Message); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
        finally { ExportButton.IsEnabled = true; }
    }
}
