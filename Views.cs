using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace CanIDelete;

public partial class MainWindow
{
    static readonly string ThemeFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CanIDelete", "theme.txt");
    bool dark;

    List<Impact>? simulation;
    string? moveParent;
    void ApplyTheme()
    {
        void Paint(string name, string light, string night) =>
            Resources[name] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
        Paint("Paper", "#FFFFFF", "#1B2030");
        Paint("CanvasBg", "#F2F4F9", "#111522");
        Paint("Ink", "#1B2239", "#F2F4FF");
        Paint("Muted", "#56637C", "#B1BBD1");
        Paint("Accent", "#5142CB", "#BEB6FF");
        Paint("Tile", "#F1F3F8", "#272E41");
        Paint("Soft", "#EEEDFF", "#373158");
        Paint("Line", "#E0E5EF", "#333C51");
        Paint("Red", "#AC3943", "#FF9A9A");
        Theme.Content = dark ? "\uE706" : "\uE708";
        Theme.ToolTip = dark ? "Usar tema claro" : "Usar tema oscuro";
        Animate(ContentArea);
    }
    void ToggleTheme(object sender, RoutedEventArgs e)
    {
        dark = !dark;
        ApplyTheme();
        if (!rememberTheme) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ThemeFile)!);
            File.WriteAllText(ThemeFile, dark ? "dark" : "light");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Theme.ToolTip = "Cambio temporal. No se pudo guardar el tema."; }
    }
    static void Animate(UIElement panel)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(.25, 1, TimeSpan.FromMilliseconds(185)) { FillBehavior = FillBehavior.Stop });
        var shift = new TranslateTransform();
        panel.RenderTransform = shift;
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(7, 0, TimeSpan.FromMilliseconds(215))
        { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
    }
    void TabClick(object s, RoutedEventArgs e) => Render(int.Parse((string)((Button)s).Tag));
    void PreviewDelete(object s, RoutedEventArgs e) { moveParent = null; Render(3); }
    void PreviewMove(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Destino hipotético · no se moverá ningún archivo" };
        if (d.ShowDialog(this) != true) return;
        try
        {
            var changes = report!.Simulate(d.FolderName);
            moveParent = d.FolderName;
            simulation = changes;
            Render(3);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se puede simular ese destino"); }
    }
    string ShortPath(string path) => Scanner.Inside(path, root) ? Path.GetRelativePath(root, path) : path;
    System.Collections.Generic.List<Entry> visibleEntries = [];
    void ClearFilter(object sender, RoutedEventArgs args) => Search.Clear();
    void SearchChanged(object sender, TextChangedEventArgs args) => ApplyFilter();
    void ShowOmitted(object sender, RoutedEventArgs args)
    {
        if (report == null) return;
        var formats = report.OmittedFormats.OrderByDescending(p => p.Value).Take(25)
            .Select(p => $"{p.Key}    ·    {p.Value:N0}");
        var message = $"{report.Parsed:N0} archivos leídos, incluidos {report.Partial:N0} con cobertura parcial.\n" +
            $"{report.Warnings.Count:N0} avisos de lectura o de destino.\n\n" +
            (report.Unsupported == 0 ? "No se omitieron archivos por formato." : $"{report.Unsupported:N0} archivos sin lector compatible\n\n" +
              string.Join("\n", formats) + (report.OmittedFormats.Count > 25 ? "\n… consulta el informe para ver el resto." : "")) +
            "\n\nLos archivos sin lector pueden ser destinos de enlaces. No se han leído sus referencias salientes.";
        MessageBox.Show(this, message, "Cobertura del análisis");
    }
    void ApplyFilter()
    {
        var q = Search.Text.Trim();
        SearchHint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var subset = q.Length == 0 ? visibleEntries : visibleEntries.Where(e => e.Source.Contains(q, StringComparison.OrdinalIgnoreCase)
             || e.Destination.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Detail.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        Rows.ItemsSource = subset;
        Rows.Visibility = subset.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = subset.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (subset.Count > 0) Rows.ScrollIntoView(subset[0]);
        else if (q.Length > 0) { Hint.Text = "No hay coincidencias"; Help.Text = "Prueba con otro nombre o limpia el filtro."; }
    }
    void Render(int tab)
    {
        if (report == null) return;

        foreach (Button b in Actions.Children)
        {
            bool active = (string)b.Tag == tab.ToString();
            b.SetResourceReference(BackgroundProperty, active ? "Soft" : "Paper");
            b.SetResourceReference(ForegroundProperty, active ? "Accent" : "Muted");
        }
        Search.Clear();
        FilterBox.Visibility = tab == 2 ? Visibility.Collapsed : Visibility.Visible;
        GraphScroll.Visibility = GraphTools.Visibility = tab == 2 ? Visibility.Visible : Visibility.Collapsed;
        Simulator.Visibility = tab == 3 ? Visibility.Visible : Visibility.Collapsed;
        Rows.Visibility = Empty.Visibility = Visibility.Collapsed;
        Summary.Text = $"{report.Parsed:N0} analizados  ·  {report.Unsupported:N0} sin soporte  ·  {report.Partial:N0} con lectura parcial";
        Headline.Text = tab switch
        {
            1 => "Enlaces rotos en el análisis",
            2 => "Mapa de dependencias",
            3 => "Simulación de impacto",
            4 => "Avisos de lectura",
            _ => report.Matches.Count > 0 ? "Enlaces al elemento" : report.Parsed == 0 ? "Sin documentos analizados" : report.Warnings.Count > 0 ? "Análisis con avisos" : "Sin enlaces detectados"
        };
        Animate(ContentArea);
        if (tab == 2) { DrawGraph(); return; }
        var list = tab switch
        {
            1 => report.Broken.Select(e => e with { Detail = "Falta  ·  " + ShortPath(e.Destination), AtRisk = true }).ToList(),
            4 => report.Warnings.Select(e => e.Destination.Length == 0 ? e : e with { Detail = e.Detail + " " + e.Destination }).ToList(),
            _ => report.Matches.Select(e => e with { Detail = "→  " + e.Detail }).ToList()
        };
        if (tab == 3)
        {
            if (moveParent == null) simulation = report.Simulate(null);
            var impacts = simulation!;
            bool moving = moveParent != null;
            MovePreview.SetResourceReference(BackgroundProperty, moving ? "Soft" : "Tile");
            DeletePreview.SetResourceReference(BackgroundProperty, moving ? "Tile" : "Soft");
            SimInfo.Text = (moving ? "Destino hipotético · " + Path.Combine(moveParent!, Path.GetFileName(target)) + "\n" : "") +
                $"{impacts.Count(i => i.AtRisk)} en riesgo  ·  {impacts.Count(i => !i.AtRisk)} conservados  ·  No se modificará nada.";
            list = impacts.Select(i => new Entry(i.Source, moving ? i.After : i.Destination,
                i.Detail + "  ·  " + ShortPath(moving ? i.After : i.Destination))
            { AtRisk = i.AtRisk }).ToList();
        }
        visibleEntries = list.Select(e => e with { DisplayPath = Path.GetDirectoryName(e.Source) == root ? "Carpeta de búsqueda" : ShortPath(e.Source) }).ToList();
        Hint.Text = tab switch { 1 => "No hay destinos ausentes detectados", 3 => "Sin enlaces afectados detectados", 4 => "No hubo avisos de lectura", _ => "Ninguna referencia encontrada" };
        Help.Text = tab switch { 1 => "Los enlaces externos y los destinos que no se pueden comprobar quedan fuera de esta lista.", 3 => "Los enlaces que ya están rotos se muestran por separado.", 4 => "El análisis solo cubre los formatos compatibles.", _ => "Prueba con una carpeta de búsqueda más amplia." };
        if (tab == 0 && report.Parsed == 0) { Hint.Text = "No se pudieron comprobar referencias"; Help.Text = "Consulta la cobertura y los avisos o elige otra carpeta."; }
        ApplyFilter();
    }
}
