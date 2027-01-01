using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace CanIDelete;

public sealed partial record Entry
{
    [JsonIgnore] public string Column { get; init; } = "";
    [JsonIgnore] public string ColumnDetail { get; init; } = "";
    [JsonIgnore] public string Subline { get; init; } = "";
    [JsonIgnore] public string BadgeText { get; init; } = "";
    [JsonIgnore] public string BadgeTone { get; init; } = "";
    [JsonIgnore] public bool HasBadge => BadgeText.Length != 0;
    [JsonIgnore] public long Bytes { get; init; }
    [JsonIgnore] public int Group { get; init; }
    [JsonIgnore] public int Uses { get; init; }
    [JsonIgnore] public bool HasSubline => Subline.Length != 0;
    [JsonIgnore] public string FileTag => Kind.Length > 4 ? Kind[..4] : Kind.Length == 0 ? "···" : Kind;
    [JsonIgnore] public string Color => Kind switch
    {
        "HTML" or "HTM" or "XML" or "PPTX" or "PPT" or "OBJ" or "BLEND" => "#E06C3B",
        "CSS" or "SCSS" or "PSD" or "PSB" or "DOCX" or "TS" or "TSX" => "#3B82F6",
        "TXT" or "MD" or "JSON" or "YAML" or "INI" => "#64748B",
        "JS" or "MJS" or "JSX" or "PY" => "#D99A26",
        "WAV" or "MP3" or "OGG" or "FLAC" or "RPP" or "ALS" => "#D9468F",
        "PDF" or "AI" or "INDD" or "IDML" => "#E04F5F",
        "CS" or "CSPROJ" or "SVG" or "PRPROJ" or "MP4" or "MOV" or "AEPX" => "#8B63E6",
        "PNG" or "JPEG" or "WEBP" or "JPG" or "GIF" or "XLSX" or "CSV" => "#10B981",
        "VUE" => "#10B981",
        _ => "#607D9C"
    };
}

public partial class MainWindow
{
    bool showDetails = true;
    int sortColumn = -1;
    bool descending;
    bool onlyUnlinked;
    readonly List<(string Path, string Scope)> recent = [];
    CancellationTokenSource? reading;
    int copyFeedbackId;
    static readonly string[] Names = ["Referencias", "Enlaces rotos", "Mapa de dependencias", "Simulación", "Avisos", "Recursos", "Cobertura", "Contenido", "Espacio", "Duplicados", "Cambios"];

    void Remember()
    {
        if (target.Length == 0 || root == demoRoot) return;
        recent.RemoveAll(p => p.Path.Equals(target, StringComparison.OrdinalIgnoreCase));
        recent.Insert(0, (target, root));
        if (recent.Count > 8) recent.RemoveAt(recent.Count - 1);
        RecentItems.Children.Clear();
        NoRecent.Visibility = Visibility.Collapsed;
        foreach (var item in recent)
        {
            var button = new Button
            {
                Content = new TextBlock
                {
                    Text = Path.GetFileName(item.Path),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap
                },
                ToolTip = item.Path,
                Style = (Style)FindResource("rail")
            };
            button.Click += (_, _) =>
            {
                if (current != null) return;
                if (Scanner.Probe(item.Path) != true) { MessageBox.Show(this, "El archivo ya no está disponible."); return; }
                SelectTarget(item.Path);
                SetRoot(item.Scope);
            };
            RecentItems.Children.Add(button);
        }
    }
    void Audit(object sender, RoutedEventArgs e)
    {
        if (current != null) return;
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Revisar solo el contenido de este proyecto" };
        if (dialog.ShowDialog(this) != true) return;
        SelectTarget(dialog.FolderName);
        SetRoot(target);
        Start(sender, e);
    }
    void Home(object sender, RoutedEventArgs e)
    {
        if (current != null) return;
        target = "";
        SetRoot("");
        Hint.Text = "¿Qué pasaría si lo borras?";
        Help.Text = "Arrastra aquí un archivo o una carpeta para ver todas sus referencias y simular cambios sin tocar los originales.";
    }
    void ResetWorkspace()
    {
        reading?.Cancel();
        ResetStorage();
        bool welcome = target == "";
        ResultsGrid.Visibility = SideData.Visibility = ViewDetail.Visibility = Visibility.Collapsed;
        TopTools.Visibility = TargetBar.Visibility = Header.Visibility = welcome ? Visibility.Collapsed : Visibility.Visible;
        WelcomeArt.Visibility = WelcomeButtons.Visibility = WelcomeCards.Visibility = welcome ? Visibility.Visible : Visibility.Collapsed;
        DropDashed.Visibility = Visibility.Collapsed;
        DropZone.SetResourceReference(BackgroundProperty, "Paper");
        Footnote.Text = "Los originales se conservan.";
        Scan.Content = "Analizar";
    }
    void SortFiles(object sender, RoutedEventArgs e)
    {
        int col = sender == SortName ? 0 : 1;
        descending = sortColumn == col && !descending;
        sortColumn = col;
        SortList();
        ApplyFilter();
    }
    void SortList()
    {
        var title = currentTab switch
        {
            1 => "Destino ausente", 3 => "Impacto", 4 => "Motivo", 5 => "Origen", 7 => "Referencias", 0 when indirect => "A través de",
            8 => "Tamaño", 9 => "Grupo", 10 => "Cambio",
            0 when report?.Folder == true => "Destino", _ => "Ubicación"
        };
        string arrow = descending ? "   ↓" : "   ↑";
        SortName.Content = "Nombre" + (sortColumn == 0 ? arrow : "");
        SortPath.Content = title + (sortColumn == 1 ? arrow : "");
        if (sortColumn < 0) return;
        string Key(Entry entry) => sortColumn == 0 ? entry.Title : currentTab == 8 ? entry.Bytes.ToString("D20")
            : currentTab == 9 ? entry.Group.ToString("D10") : currentTab == 10 ? entry.BadgeText
            : currentTab == 7 ? entry.Uses.ToString("D10") : entry.Column;
        var ordered = descending ? visibleEntries.OrderByDescending(Key, StringComparer.CurrentCultureIgnoreCase)
            : visibleEntries.OrderBy(Key, StringComparer.CurrentCultureIgnoreCase);
        visibleEntries = ordered.ThenBy(e => e.Source, StringComparer.OrdinalIgnoreCase).ToList();
    }
    void ToggleDetail(object s, RoutedEventArgs e)
    {
        showDetails = !showDetails;
        DisplayDetails();
    }
    void DisplayDetails()
    {
        Details.Visibility = showDetails && Rows.SelectedItem != null ? Visibility.Visible : Visibility.Collapsed;
        ViewDetail.SetResourceReference(BackgroundProperty, showDetails ? "Soft" : "Transparent");
        if (!showDetails) ViewDetail.Background = Brushes.Transparent;
        ViewDetail.SetResourceReference(ForegroundProperty, showDetails ? "Accent" : "Muted");
    }
    void InspectTarget(object sender, RoutedEventArgs e)
    {
        if (current != null || Rows.SelectedItem is not Entry entry || Scanner.Probe(entry.Source) != true) return;
        var old = root;
        SelectTarget(entry.Source);
        if (!Directory.Exists(target) || !Scanner.Inside(old, target)) SetRoot(old);
        if (Scan.IsEnabled) Start(Scan, e);
    }
    void OpenRow(object s, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Rows, e.OriginalSource as DependencyObject) is ListBoxItem) InspectGraph(s, e);
    }
    void RowKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.OriginalSource is ListBoxItem) { e.Handled = true; InspectGraph(s, e); }
        if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; CopySelected(s, e); }
    }
    void InspectGraph(object s, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Entry item) return;
        Navigate(item.Source);
        Render(2);
    }
    void Reveal(object s, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Entry item) return;
        try
        {
            if (Scanner.Probe(item.Source) != true) throw new IOException("El archivo no está disponible.");
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(explorer, "/select,\"" + item.Source + "\"") { UseShellExecute = false });
        }
        catch (Exception err) { MessageBox.Show(this, err.Message, "Explorador"); }
    }
    async void CopySelected(object s, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Entry item) return;
        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine,SelectedPaths()));
            int id = ++copyFeedbackId;
            CopyGlyph.Text = "\uE73E";
            CopyGlyph.SetResourceReference(ForegroundProperty, "SuccessFg");
            CopyCaption.Text = Rows.SelectedItems.Count > 1 ? "Rutas copiadas" : "Ruta copiada";
            CopyCaption.SetResourceReference(ForegroundProperty, "SuccessFg");
            await Task.Delay(1500);
            if (copyFeedbackId == id)
            {
                CopyGlyph.Text = "\uE8C8";
                CopyGlyph.ClearValue(ForegroundProperty);
                CopyCaption.Text = Rows.SelectedItems.Count > 1 ? "Copiar rutas" : "Copiar ruta";
                CopyCaption.ClearValue(ForegroundProperty);
            }
        }
        catch (Exception err) { MessageBox.Show(this, err.Message); }
    }

    static FrameworkElement IconFor(Entry entry, double width = 46, double height = 26)
    {
        var color = (Color)ColorConverter.ConvertFromString(entry.Color);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var grid = new Grid { Width = width, Height = height };
        grid.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = brush, Opacity = 0.12 });
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new Ellipse { Width = 5.5, Height = 5.5, Fill = brush, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
        var tag = new TextBlock
        {
            Text = entry.FileTag,
            FontFamily = new FontFamily("Cascadia Mono, JetBrains Mono, Consolas"),
            FontSize = entry.FileTag.Length > 3 ? 9.5 : 10,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        tag.SetResourceReference(ForegroundProperty, "Ink");
        row.Children.Add(tag);
        grid.Children.Add(row);
        return grid;
    }

    async void RowSelected(object sender, SelectionChangedEventArgs args)
    {
        reading?.Cancel();
        DisplayDetails();
        Miniature.Source = null;
        Miniature.Visibility = Visibility.Collapsed;
        UpdatePackButton();
        if (Rows.SelectedItem is not Entry item || report == null) return;
        var snapshot = report;
        var pair = currentTab == 5 ? (From: item.Destination, To: item.Source) : (From: item.Source, To: item.Destination);
        DetailsName.Text = item.Title;
        DetailIcon.Content = IconFor(item, 48, 30);
        DetailsPath.Text = root == demoRoot ? "Proyecto de ejemplo\\" + ShortPath(item.Source) : Compact(item.Source);
        DetailsPath.ToolTip = item.Source;
        copyFeedbackId++;
        CopyGlyph.Text = "\uE8C8";
        CopyGlyph.ClearValue(ForegroundProperty);
        CopyCaption.Text = "Copiar ruta";
        CopyCaption.ClearValue(ForegroundProperty);
        bool available = !(currentTab == 5 && item.AtRisk) && (currentTab != 10 || report.Inventory.ContainsKey(item.Source));
        InspectMapButton.IsEnabled = available;
        RevealButton.IsEnabled = available;
        AnalyzeItem.IsEnabled = available && item.Source != target;
        DetailsType.Text = item.Kind.Length == 0 ? "Elemento local" : "Archivo " + item.Kind;
        RelationTitle.Text = (currentTab switch { 5 => "Utilizado por", 1 => "Falta este destino", 0 when indirect => "Enlace indirecto", 0 => "Hace referencia a", _ => Names[currentTab] }).ToUpperInvariant();
        DetailsRelation.Text = currentTab is 1 or 5 || currentTab == 0 && !indirect ? ShortPath(item.Destination) : item.Detail;
        DetailsRelation.ToolTip = item.Destination;
        Evidence.Visibility = Visibility.Collapsed;
        if (Rows.SelectedItems.Count > 1) { DescribeSelection(snapshot); return; }
        if (currentTab >= 8 || currentTab == 7) { DescribeFile(snapshot,item); return; }
        if (currentTab is not (0 or 1 or 5)) return;
        using var next = new CancellationTokenSource();
        reading = next;
        try
        {
            var result = await Task.Run(() => ReferenceEvidence.Find(snapshot, pair.From, pair.To, next.Token));
            if (next.IsCancellationRequested || result == null || snapshot != report) return;
            EvidenceTitle.Text = $"Línea {result.Number:N0} en {Path.GetFileName(pair.From)}";
            Snippet.Inlines.Clear();
            Snippet.Inlines.Add(new Run(result.Left));
            var focus = new Run(result.Link) { FontWeight = FontWeights.Bold };
            focus.SetResourceReference(TextElement.ForegroundProperty, "Accent");
            Snippet.Inlines.Add(focus);
            Snippet.Inlines.Add(new Run(result.Right));
            Evidence.Visibility = Visibility.Visible;
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or ArgumentException or UnauthorizedAccessException or System.Text.RegularExpressions.RegexMatchTimeoutException) { }
        finally { if (reading == next) reading = null; }
    }
}
