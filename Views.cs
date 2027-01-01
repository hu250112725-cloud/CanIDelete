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
    static readonly string OnboardingFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CanIDelete", "onboarding.txt");
    internal bool dark;

    List<Impact>? simulation;
    string? moveParent, renameTo;

    void ApplyBackdropBrush()
    {
        var color = micaActive
            ? (dark ? "#D40D0E12" : "#D8F3F4F6")
            : (dark ? "#0D0E12" : "#F3F4F6");
        Resources["SidebarBg"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }

    void ApplyTheme()
    {
        void Paint(string name, string light, string night)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
            brush.Freeze();
            Resources[name] = brush;
        }

        // Calm Minimalist Palette (Things 3 / Linear / Craft inspired — softer contrast, zero visual harshness)
        Paint("WindowBase", "#F6F6F7", "#101114");
        Paint("CanvasBg", "#F6F6F7", "#101114");
        Paint("Paper", "#FFFFFF", "#15171C");
        Paint("SurfaceElevated", "#FFFFFF", "#1B1E25");
        Paint("Tile", "#F3F4F6", "#1A1D24");
        Paint("Hover", "#ECEEF1", "#222630");
        Paint("Soft", "#EFF3FF", "#1E263B");
        Paint("SelectionBorder", "#D6E0FF", "#2D3B5E");
        Paint("Ink", "#16181D", "#EEF0F4");
        Paint("Muted", "#646B78", "#8F96A4");
        Paint("TextDisabled", "#9BA1AE", "#5A606D");
        Paint("Line", "#ECEEF2", "#21252F");
        Paint("BorderStrong", "#D5D9E2", "#313746");
        Paint("Dot", "#DCE0E8", "#252A36");

        Paint("Accent", "#2F5CE0", "#6E95FF");
        Paint("AccentSolid", "#2F5CE0", "#3B66E5");
        Paint("SuccessFg", "#167A3D", "#4ADE80");
        Paint("SuccessBg", "#EAF7EF", "#14291E");
        Paint("Caution", "#945708", "#FBBF24");
        Paint("AmberBg", "#FEF5E4", "#2B2212");
        Paint("Red", "#C42B1C", "#F87171");
        Paint("DangerBg", "#FDEEEF", "#31191D");
        Paint("InfoBg", "#EFF3FF", "#1B243D");

        Paint("HudBg", "#F0FFFFFF", "#F01B1E25");
        Paint("ScrollbarThumb", "#30646B78", "#308F96A4");
        Paint("ScrollbarThumbHover", "#68646B78", "#688F96A4");
        Paint("ModalScrim", "#470B0C0E", "#75050608");

        ApplyBackdropBrush();
        if (IsLoaded) NativeChrome.TryApply(this, dark, enableMica: micaActive);

        Theme.Content = dark ? "\uE706" : "\uE708";
        Theme.ToolTip = dark ? "Usar tema claro" : "Usar tema oscuro";
        if (report != null && currentTab == 2) DrawGraph();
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
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0.45, 1, TimeSpan.FromMilliseconds(150)) { FillBehavior = FillBehavior.Stop });
        var shift = new TranslateTransform();
        panel.RenderTransform = shift;
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(165))
        { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
    }

    void TabClick(object s, RoutedEventArgs e)
    {
        CloseRepair();
        Render(int.Parse((string)((Button)s).Tag));
    }
    void PreviewDelete(object s, RoutedEventArgs e) { renameTo = moveParent = null; Render(3); }
    void EnterRename(object sender, RoutedEventArgs e)
    {
        RenameBox.Visibility = Visibility.Visible;
        RenameInput.Text = renameTo ?? Path.GetFileName(target);
        RenameInput.Focus();
        RenameInput.Select(0, report!.Folder ? RenameInput.Text.Length : Path.GetFileNameWithoutExtension(RenameInput.Text).Length);
    }
    void TestRename(object sender, RoutedEventArgs e)
    {
        try
        {
            var changes = report!.SimulateRename(RenameInput.Text);
            renameTo = RenameInput.Text;
            moveParent = Path.GetDirectoryName(target);
            simulation = changes;
            Render(3);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se puede simular ese nombre"); }
    }
    void PreviewMove(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Destino hipotético · no se moverá ningún archivo" };
        if (d.ShowDialog(this) != true) return;
        try
        {
            var changes = report!.Simulate(d.FolderName);
            renameTo = null;
            moveParent = d.FolderName;
            simulation = changes;
            Render(3);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se puede simular ese destino"); }
    }
    string ShortPath(string path) => Scanner.Inside(path, root) ? Path.GetRelativePath(root, path) : path;
    List<Entry> visibleEntries = [];
    void ClearFilter(object sender, RoutedEventArgs args) => Search.Clear();
    void SearchChanged(object sender, TextChangedEventArgs args) => ApplyFilter();
    void ShowOmitted(object sender, RoutedEventArgs args)
    {
        if (report == null) return;
        CloseRepair();
        Render(6);
    }
    string originalHint = "", originalHelp = "";
    void ApplyFilter()
    {
        var q = Search.Text.Trim();
        SearchHint.Visibility = SearchKeycap.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var subset = q.Length == 0 ? visibleEntries : visibleEntries.Where(e => e.Source.Contains(q, StringComparison.OrdinalIgnoreCase)
             || e.BadgeText.Contains(q, StringComparison.OrdinalIgnoreCase)
             || e.Destination.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Detail.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        CountLabel.Text = q.Length > 0 ? $"{subset.Count:N0} / {visibleEntries.Count:N0}" :
            subset.Count == 1 ? "1 resultado" : $"{subset.Count:N0} resultados";
        if (report == null) return;
        Rows.ItemsSource = subset;
        ResultsGrid.Visibility = ViewDetail.Visibility = subset.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Rows.SelectedIndex = subset.Count > 0 ? 0 : -1;
        UpdatePackButton();
        Rows.Visibility = subset.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = subset.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (subset.Count > 0) Rows.ScrollIntoView(subset[0]);
        else if (q.Length > 0) { Hint.Text = "No hay coincidencias"; Help.Text = "Prueba con otro nombre o limpia el filtro."; }
        else { Hint.Text = originalHint; Help.Text = originalHelp; }
    }
    bool indirect;
    void ToggleDepth(object s, RoutedEventArgs e)
    {
        if (currentTab == 7) { onlyUnlinked = !onlyUnlinked; Render(7); }
        else { indirect = !indirect; Render(0); }
    }
    int currentTab;

    void StyleSegButton(Button btn, bool active)
    {
        btn.SetResourceReference(BackgroundProperty, active ? "SurfaceElevated" : "Transparent");
        if (!active) btn.Background = Brushes.Transparent;
        btn.SetResourceReference(BorderBrushProperty, active ? "Line" : "Transparent");
        if (!active) btn.BorderBrush = Brushes.Transparent;
        btn.SetResourceReference(ForegroundProperty, active ? "Ink" : "Muted");
        btn.FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium;
    }

    void Render(int tab)
    {
        if (report == null) return;

        RenameBox.Visibility = Visibility.Collapsed;
        currentTab = tab;
        ViewHeading(report, tab);
        reading?.Cancel();
        StorageBar.Visibility = tab >= 8 ? Visibility.Visible : Visibility.Collapsed;
        if (tab != 0) indirect = false;
        SwitchDepth.Visibility = tab == 0 && report.Indirect.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SwitchDepth.Content = indirect ? "Ver directos" : $"Ver indirectos  {report.Indirect.Count:N0}";
        if (tab == 7)
        {
            SwitchDepth.Visibility = Visibility.Visible;
            SwitchDepth.Content = onlyUnlinked ? "Mostrar todos" : $"Sin referencias  {report.Unlinked:N0}";
        }
        foreach (var b in Actions.Children.OfType<Button>())
        {
            bool active = (string)b.Tag == tab.ToString();
            b.Background = Brushes.Transparent;
            b.BorderBrush = Brushes.Transparent;
            if (active)
            {
                b.SetResourceReference(BackgroundProperty, "Soft");
                b.SetResourceReference(BorderBrushProperty, "Accent");
            }
            b.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            b.SetResourceReference(ForegroundProperty, active ? "Ink" : "Muted");
        }
        Search.Clear();
        FilterBox.Visibility = tab is 2 or 6 ? Visibility.Collapsed : Visibility.Visible;
        GraphFrame.Visibility = GraphScroll.Visibility = GraphTools.Visibility = tab == 2 ? Visibility.Visible : Visibility.Collapsed;
        Simulator.Visibility = tab == 3 ? Visibility.Visible : Visibility.Collapsed;
        ViewDetail.Visibility = ResultsGrid.Visibility = Rows.Visibility = Empty.Visibility = Visibility.Collapsed;
        Formats.Visibility = tab == 6 ? Visibility.Visible : Visibility.Collapsed;
        ContextInfo.Text = tab switch
        {
            0 when indirect => "Estos archivos usan un intermediario. No perderían su enlace directo al eliminar la selección.",
            1 => "Destinos ausentes en toda la búsqueda, incluso si no afectan a tu selección.",
            4 => "Archivos que no se pudieron leer o destinos cuyo estado no se pudo verificar.",
            5 => report.Folder ? "Recursos externos utilizados desde la carpeta seleccionada." : "Recursos que necesita el archivo seleccionado.",
            6 => "La lectura parcial reconoce ciertos enlaces. Un archivo sin lector puede recibir enlaces, pero no se examina su contenido.",
            7 when onlyUnlinked => "Pueden ser puntos de entrada o recursos usados desde fuera. Revisa cada archivo antes de decidir.",
            7 when report.IsAudit => "Selecciona un archivo para ver su mapa o analizarlo dentro del proyecto.",
            7 => "Archivos de la carpeta, ordenados por número de documentos que los usan desde fuera.",
            _ => ""
        };
        ContextInfo.Visibility = ContextInfo.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Animate(ContentArea);
        if (tab == 6)
        {
            Formats.ItemsSource = report.Coverage.Values.OrderByDescending(f => f.Total).ThenBy(f => f.Extension).ToList();
            if (Formats.Items.Count == 0) ContextInfo.Text = "No hay archivos locales disponibles para clasificar. Revisa los avisos.";
            return;
        }
        if (tab == 2) { DrawGraph(); return; }
        var list = tab switch
        {
            8 or 9 or 10 => StorageRows(tab),
            0 when indirect => report.Indirect.Select(d => new Entry(d.Source, d.Via, $"{d.Depth} pasos  ·  A través de " + ShortPath(d.Via))
                { BadgeText = $"{d.Depth} pasos", BadgeTone = "neutral" }).ToList(),
            1 => report.Broken.Select(e => e with
                { Detail = "Falta  ·  " + ShortPath(e.Destination), CanLocate = true, AtRisk = true, BadgeText = "Falta", BadgeTone = "danger" }).ToList(),
            5 => report.Outgoing.Select(e => new Entry(e.Destination, e.Source, e.Detail + "  ·  Desde " + ShortPath(e.Source))
                { AtRisk = e.AtRisk, BadgeText = e.AtRisk ? "Ausente" : "", BadgeTone = e.AtRisk ? "danger" : "" }).ToList(),
            7 => onlyUnlinked ? report.Contents.Where(e => e.Uses == 0).ToList() : report.Contents,
            4 => report.Warnings.Select(e => e.Destination.Length == 0
                ? e with { BadgeText = "Aviso", BadgeTone = "warning" }
                : e with { Detail = e.Detail + " " + e.Destination, BadgeText = "Aviso", BadgeTone = "warning" }).ToList(),
            _ => report.Matches.Select(e => e with { Detail = "→  " + e.Detail }).ToList()
        };
        if (tab == 3)
        {
            if (moveParent == null) simulation = report.Simulate(null);
            var impacts = simulation!;
            bool moving = moveParent != null;
            StyleSegButton(DeletePreview, !moving);
            StyleSegButton(MovePreview, moving && renameTo == null);
            StyleSegButton(RenamePreview, renameTo != null);
            string targetLabel = moving
                ? (moveParent == demoRoot ? "Proyecto de ejemplo\\" + (renameTo ?? Path.GetFileName(target)) : Compact(Path.Combine(moveParent!, renameTo ?? Path.GetFileName(target))))
                : "";
            SimInfo.Text = (moving ? "Destino · " + targetLabel + "  ·  " : "") +
                $"{impacts.Count(i => i.AtRisk)} en riesgo  ·  {impacts.Count(i => !i.AtRisk)} conservados  ·  Sin cambios reales";
            static string ShortSimBadge(string detail, bool atRisk, bool isMoving) =>
                !atRisk ? "Conservado" : isMoving ? "Revisar ruta" : detail.Length > 18 ? "Se romperá" : detail;
            list = impacts.Select(i => new Entry(i.Source, moving ? i.After : i.Destination,
                i.Detail + "  ·  " + ShortPath(moving ? i.After : i.Destination))
            {
                AtRisk = i.AtRisk,
                BadgeText = ShortSimBadge(i.Detail, i.AtRisk, moving),
                BadgeTone = i.AtRisk ? (moving ? "warning" : "danger") : "success"
            }).ToList();
        }
        visibleEntries = list.Select(e =>
        {
            string path = Path.GetDirectoryName(e.Source) ?? "";
            string dir = path.Equals(root, StringComparison.OrdinalIgnoreCase) ? "Carpeta raíz" : ShortPath(path);
            bool extra = tab != 0 || indirect || report.Folder;
            string col = extra ? tab is 1 or 5 || indirect ? ShortPath(e.Destination) : e.Detail : dir;
            string detail = e.HasBadge
                ? tab == 3 ? ShortPath(e.Destination)
                  : tab == 4 ? e.Detail
                  : col
                : col;
            return e with { DisplayPath = dir, Column = col, ColumnDetail = detail, Subline = extra ? dir : "" };
        }).ToList();
        sortColumn = tab is 3 or 7 or 9 or 10 ? -1 : tab == 8 ? 1 : 0;
        descending = tab == 8;
        SortList();
        Hint.Text = tab switch { 1 => "No hay destinos ausentes detectados", 3 => "Sin enlaces afectados detectados", 4 => "No hubo avisos de lectura", _ => "Ninguna referencia encontrada" };
        Help.Text = tab switch { 1 => "Los enlaces externos y los destinos que no se pueden comprobar quedan fuera de esta lista.", 3 => "Los enlaces que ya están rotos se muestran por separado.", 4 => "El análisis solo cubre los formatos compatibles.", _ => "Prueba con una carpeta de búsqueda más amplia." };
        if (tab == 0 && report.Parsed == 0 && report.Matches.Count == 0) { Hint.Text = "No se pudieron comprobar referencias"; Help.Text = "Consulta la cobertura y los avisos o elige otra carpeta."; }
        if (tab == 5) { Hint.Text = "No se detectaron enlaces salientes"; Help.Text = "Consulta si existe un lector para tu archivo en Formatos."; }
        if (tab == 7) { Hint.Text = "Sin archivos locales en la carpeta"; Help.Text = "Las ubicaciones omitidas se detallan en Avisos."; }
        if (tab == 7 && onlyUnlinked) { Hint.Text = "Sin archivos que coincidan"; Help.Text = "Pulsa Mostrar todos para volver al proyecto."; }
        if (tab >= 8) StorageEmpty(tab);
        originalHint = Hint.Text; originalHelp = Help.Text;
        ApplyFilter();
        if (tab == 9 && report.Duplicates == null && !verificationStarted) CheckCopies();
        if (tab >= 8) Actions.Children.OfType<Button>().First(b => (string)b.Tag == tab.ToString()).BringIntoView();
    }
}
