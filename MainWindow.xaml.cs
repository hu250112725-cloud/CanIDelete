using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;

namespace CanIDelete;

public partial class App : Application { }
public partial class MainWindow : Window
{
    string target = "", root = "";
    string? demoRoot;
    CancellationTokenSource? current;
    Report? report;
    public MainWindow() : this(true) { }
    readonly bool rememberTheme;
    public MainWindow(bool rememberTheme)
    {
        this.rememberTheme = rememberTheme;
        InitializeComponent();
        if (rememberTheme) try { dark = File.ReadAllText(ThemeFile) == "dark"; } catch (IOException) { } catch (UnauthorizedAccessException) { }
        ApplyTheme();
        Closed += (_, _) => current?.Cancel();
        var args = Environment.GetCommandLineArgs();
        if (args.Length > 1 && Path.Exists(args[1])) SelectTarget(args[1]);
    }
    void SelectTarget(string path)
    {
        target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        Target.Text = Path.GetFileName(target);
        TargetHelp.Text = target; TargetHelp.ToolTip = target; TargetIcon.Text = Directory.Exists(target) ? "\uE8B7" : "\uE8A5";
        RootButton.IsEnabled = true;
        Target.ToolTip = target;
        SetRoot(Path.GetDirectoryName(target) ?? "");
    }
    void SetRoot(string path)
    {
        root = path;
        Scope.Text = root == demoRoot ? "Proyecto de ejemplo" : root.Length == 0 ? "Elige otra carpeta para buscar." : root;
        Scope.ToolTip = root;
        Scan.IsEnabled = target != "" && root != "";
        report = null;
        visibleEntries = [];
        Search.Clear();
        FilterBox.Visibility = Visibility.Collapsed;
        moveParent = graphCenter = null;
        simulation = null;
        ExportButton.Visibility = GraphTools.Visibility = GraphScroll.Visibility = Simulator.Visibility = Visibility.Collapsed;
        Plot.Children.Clear();
        Headline.Text = "Referencias encontradas";
        Summary.Text = "Inicia el análisis para comprobar los enlaces.";
        Actions.Visibility = Rows.Visibility = Visibility.Collapsed;
        Rows.ItemsSource = null;
        Empty.Visibility = Visibility.Visible;
        Hint.Text = "Listo para analizar";
        Help.Text = "Revisa la ubicación y pulsa «Analizar referencias».";
    }
    void Dropped(object sender, DragEventArgs e)
    {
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
            File.WriteAllText(Path.Combine(dir, "Guía.md"), "![Marca](./marca.svg) [Anexo](./anexo.pdf)");
            File.WriteAllText(Path.Combine(dir, "Estilos.css"), "body{background:url('marca.svg')}");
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
        SetRoot(root);
        using var cts = new CancellationTokenSource();
        current = cts;
        Demo.IsEnabled = Inputs.IsEnabled = false;
        Scan.Content = "Cancelar análisis";
        Headline.Text = "Buscando referencias…";
        Summary.Text = "Leyendo documentos locales";
        Busy.Visibility = Visibility.Visible;
        Empty.Visibility = Visibility.Collapsed;
        var progress = new Progress<string>(x => { if (current == cts) Summary.Text = x; });
        try
        {
            report = await Task.Run(() => Scanner.Run(target, root, cts.Token, progress));
            cts.Token.ThrowIfCancellationRequested();
            Actions.Visibility = ExportButton.Visibility = Visibility.Visible;
            Tab0.Content = $"Enlaces · {report.Matches.Count}";
            Tab1.Content = $"Rotos · {report.Broken.Count}";
            Tab4.Content = $"Avisos · {report.Warnings.Count}";
            Render(0);
        }
        catch (Exception ex)
        {
            Headline.Text = ex is OperationCanceledException ? "Análisis cancelado" : "No se completó el análisis";
            Summary.Text = ex is OperationCanceledException ? "Puedes empezar de nuevo." : ex.Message;
        }
        finally
        {
            current = null;
            Busy.Visibility = Visibility.Collapsed;
            Demo.IsEnabled = Inputs.IsEnabled = true;
            Scan.Content = "Analizar referencias";
        }
    }
    void Copy(object s, RoutedEventArgs e)
    {
        try { Clipboard.SetText(((Entry)((Button)s).DataContext).Source); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }
    void Export(object s, RoutedEventArgs e)
    {
        var d = new SaveFileDialog { Title = "Informe completo con rutas locales · elige un nombre nuevo", FileName = "CanIDelete.json", Filter = "Informe JSON|*.json", OverwritePrompt = false };
        if (d.ShowDialog(this) != true) return;
        try
        {
            var json = JsonSerializer.Serialize(new { target, root, report, moveParent, simulation }, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true });
            using var file = new StreamWriter(new FileStream(d.FileName, FileMode.CreateNew, FileAccess.Write));
            file.Write(json);
        }
        catch (IOException ex) { MessageBox.Show(this, "Elige una ruta nueva para el informe.\n" + ex.Message); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }
}
