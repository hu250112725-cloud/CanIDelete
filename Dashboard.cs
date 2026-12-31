using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CanIDelete;

public partial class MainWindow
{
    sealed record CommandItem(string Icon, string Title, string Subtitle, string Shortcut, Action Run)
    {
        public bool HasSubtitle => Subtitle.Length > 0;
        public bool HasShortcut => Shortcut.Length > 0;
    }

    List<CommandItem> allCommands = [];

    void Status(bool caution)
    {
        StatusIcon.Text = caution ? "\uE7BA" : "\uE946";
        StatusIcon.SetResourceReference(ForegroundProperty, caution ? "Caution" : "Accent");
        StatusBox.SetResourceReference(BackgroundProperty, caution ? "AmberBg" : "Soft");
    }

    void SetBadge(Border box, TextBlock label, int count, string? bgKey = null, string? fgKey = null)
    {
        label.Text = count.ToString("N0");
        box.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        box.SetResourceReference(Border.BackgroundProperty, bgKey ?? "Tile");
        label.SetResourceReference(ForegroundProperty, fgKey ?? "Muted");
    }

    void Overview(Report r, TimeSpan elapsed)
    {
        int links = r.Matches.Count;
        Status(links != 0 || r.Parsed == 0 || r.Warnings.Count > 0 || r.Unsupported > 0 || r.Partial > 0);
        Headline.Text = r.SourceCount switch
        {
            0 when r.Parsed == 0 => "No se pudo comprobar el uso",
            0 => "Sin referencias detectadas",
            1 => "1 archivo enlaza con tu selección",
            _ => $"{r.SourceCount:N0} archivos enlazan con tu selección"
        };
        Summary.Text = links > 0
            ? (links == 1 ? "Se detectó 1 enlace directo." : $"Se detectaron {links:N0} enlaces directos.") + " Simula el cambio antes de mover o eliminar."
            : r.Unsupported + r.Partial + r.Warnings.Count > 0
                ? "Hay elementos sin comprobar o con lectura parcial. Revisa la cobertura antes de decidir."
                : "Solo se han comprobado los enlaces reconocidos dentro del alcance seleccionado.";

        // Progressive disclosure: only show non-zero count pills, highlight broken links & warnings semantically
        SetBadge(BadgeBox0, Badge0, links, "Soft", "Accent");
        SetBadge(BadgeBox1, Badge1, r.Broken.Count, "DangerBg", "Red");
        SetBadge(BadgeBox4, Badge4, r.Warnings.Count, "AmberBg", "Caution");
        SetBadge(BadgeBox5, Badge5, r.Outgoing.Count);
        SetBadge(BadgeBox7, Badge7, r.Contents.Count);

        Tab0.Visibility = Tab3.Visibility = r.IsAudit ? Visibility.Collapsed : Visibility.Visible;
        if (r.IsAudit)
        {
            Headline.Text = $"Proyecto de {r.Contents.Count:N0} archivos";
            Summary.Text = $"Enlaces rotos: {r.Broken.Count:N0}. Sin referencias internas: {r.Unlinked:N0}. No se ha buscado fuera de esta carpeta.";
            Status(r.Broken.Count > 0 || r.Warnings.Count > 0 || r.Parsed == 0);
        }
        SideData.Visibility = Visibility.Visible;
        Footnote.Text = "Los enlaces fuera del análisis pueden pasar inadvertidos.";
        Remember();
        Tab7.Visibility = r.Folder ? Visibility.Visible : Visibility.Collapsed;
        Intro.Visibility = Visibility.Collapsed;
        StatsBox.Visibility = Visibility.Visible;
        int read = r.Parsed - r.Partial;
        ReadBand.Width = new(read, GridUnitType.Star);
        PartBand.Width = new(r.Partial, GridUnitType.Star);
        SkipBand.Width = new(r.Unsupported, GridUnitType.Star);
        FailBand.Width = new(r.Failed, GridUnitType.Star);
        Num0.Text = read.ToString("N0");
        Num1.Text = r.Partial.ToString("N0");
        Num2.Text = r.Unsupported.ToString("N0");
        Num3.Text = r.Failed.ToString("N0");
        Timing.Text = $"{r.Parsed:N0} analizados  ·  {elapsed.TotalSeconds:N2} s" +
            (r.Reused > 0 ? $"  ·  {r.Reused:N0} en caché" : "");
    }

    // Integrated Help Modal
    void Guide(object sender, RoutedEventArgs e)
    {
        CommandOverlay.Visibility = Visibility.Collapsed;
        HelpOverlay.Visibility = Visibility.Visible;
        Animate(HelpOverlay);
    }
    void CloseHelp(object sender, RoutedEventArgs e) => HelpOverlay.Visibility = Visibility.Collapsed;
    void BackdropCloseHelp(object sender, MouseButtonEventArgs e) => HelpOverlay.Visibility = Visibility.Collapsed;
    void SwallowClick(object sender, MouseButtonEventArgs e) => e.Handled = true;

    // Raycast / Linear Style Command Palette (Ctrl+K)
    void OpenCommandPalette(object sender, RoutedEventArgs e)
    {
        if (current != null) return;
        HelpOverlay.Visibility = Visibility.Collapsed;
        BuildCommands();
        CommandInput.Text = "";
        FilterCommands();
        CommandOverlay.Visibility = Visibility.Visible;
        Animate(CommandOverlay);
        Dispatcher.BeginInvoke(() => CommandInput.Focus());
    }

    void CloseCommandPalette() => CommandOverlay.Visibility = Visibility.Collapsed;
    void BackdropCloseCommand(object sender, MouseButtonEventArgs e) => CloseCommandPalette();

    void BuildCommands()
    {
        var list = new List<CommandItem>
        {
            new("\uE8A5", "Elegir archivo…", "Selecciona un archivo para analizar sus dependencias", "Ctrl O", () => PickFile(this, new RoutedEventArgs())),
            new("\uE8B7", "Elegir carpeta…", "Selecciona una carpeta como objetivo", "", () => PickFolder(this, new RoutedEventArgs())),
            new("\uE838", "Revisar proyecto completo…", "Audita enlaces rotos y archivos sin referencias internas", "Ctrl ⇧ O", () => Audit(this, new RoutedEventArgs())),
            new("\uE768", "Explorar proyecto de ejemplo", "Carga una demostración interactiva con grafo y enlaces", "", () => Example(this, new RoutedEventArgs())),
            new(dark ? "\uE706" : "\uE708", dark ? "Cambiar a tema claro" : "Cambiar a tema oscuro", "Alterna la paleta Precision Fluent", "", () => ToggleTheme(this, new RoutedEventArgs())),
            new("\uE8F1", "Ver formatos compatibles", "Consulta extensiones y lectores disponibles", "", () => Catalog(this, new RoutedEventArgs())),
            new("\uE897", "Mostrar guía rápida y atajos", "Abre la referencia de uso y teclas rápidas", "F1", () => Guide(this, new RoutedEventArgs()))
        };

        if (target.Length > 0)
        {
            list.Insert(0, new("\uE72C", report == null ? "Iniciar análisis" : "Volver a analizar", "Ejecuta el escaneo sobre el objetivo actual", "F5", () => { if (Scan.IsEnabled) Start(Scan, new RoutedEventArgs()); }));
            list.Insert(1, new("\uE80F", "Volver al inicio", "Limpia la vista actual y muestra la zona de arrastre", "", () => Home(this, new RoutedEventArgs())));
            list.Add(new("\uE8DA", "Cambiar carpeta de búsqueda…", "Amplía o reduce el alcance del análisis", "", () => PickRoot(this, new RoutedEventArgs())));
        }

        if (report != null)
        {
            if (!report.IsAudit)
            {
                list.Add(new("\uE71B", "Ir a Referencias", $"{report.Matches.Count:N0} enlaces entrantes detectados", "Ctrl 1", () => { CloseRepair(); Render(0); }));
                list.Add(new("\uE7C1", "Ir a Simular impacto", "Prueba eliminación, traslado o cambio de nombre", "", () => { CloseRepair(); Render(3); }));
                list.Add(new("\uE8AC", "Simular cambio de nombre…", "Comprueba qué rutas cambiarían al renombrar", "", () => { CloseRepair(); Render(3); EnterRename(this, new RoutedEventArgs()); }));
            }
            list.Add(new("\uE8CE", "Abrir Mapa de dependencias", "Visualiza conexiones interactivas de nodos", "", () => { CloseRepair(); Render(2); }));
            list.Add(new("\uE7BA", "Ir a Enlaces rotos", $"{report.Broken.Count:N0} destinos ausentes en el alcance", "", () => { CloseRepair(); Render(1); }));
            list.Add(new("\uE8A7", "Ir a Recursos salientes", $"{report.Outgoing.Count:N0} archivos utilizados por la selección", "", () => { CloseRepair(); Render(5); }));
            list.Add(new("\uE9D9", "Ver Cobertura por extensión", "Detalle de archivos leídos, parciales y omitidos", "", () => { CloseRepair(); Render(6); }));
            if (ViewDetail.IsVisible)
                list.Add(new("\uE8A9", showDetails ? "Ocultar panel de detalles" : "Mostrar panel de detalles", "Alterna el inspector lateral derecho", "Ctrl I", () => ToggleDetail(this, new RoutedEventArgs())));
            list.Add(new("\uE896", "Exportar informe…", "Guarda resumen PNG, HTML o JSON", "", () => Export(this, new RoutedEventArgs())));
        }

        allCommands = list;
    }

    void FilterCommands()
    {
        var q = CommandInput.Text.Trim();
        CommandHint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var filtered = q.Length == 0
            ? allCommands
            : allCommands.Where(c => c.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || c.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        CommandList.ItemsSource = filtered;
        CommandList.SelectedIndex = filtered.Count > 0 ? 0 : -1;
    }

    void CommandQueryChanged(object sender, TextChangedEventArgs e) => FilterCommands();

    void ExecuteSelectedCommand()
    {
        if (CommandList.SelectedItem is not CommandItem cmd) return;
        CloseCommandPalette();
        cmd.Run();
    }

    void CommandKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { CloseCommandPalette(); e.Handled = true; }
        else if (e.Key == Key.Down && CommandList.Items.Count > 0)
        {
            CommandList.SelectedIndex = (CommandList.SelectedIndex + 1) % CommandList.Items.Count;
            CommandList.ScrollIntoView(CommandList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && CommandList.Items.Count > 0)
        {
            CommandList.SelectedIndex = (CommandList.SelectedIndex - 1 + CommandList.Items.Count) % CommandList.Items.Count;
            CommandList.ScrollIntoView(CommandList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            ExecuteSelectedCommand();
            e.Handled = true;
        }
    }

    void CommandListClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(CommandList, e.OriginalSource as DependencyObject) is ListBoxItem)
            ExecuteSelectedCommand();
    }

    void CommandListDoubleClick(object sender, MouseButtonEventArgs e) => ExecuteSelectedCommand();

    void Shortcuts(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;

        if (key == Key.Escape)
        {
            if (CommandOverlay.IsVisible) CloseCommandPalette();
            else if (HelpOverlay.IsVisible) HelpOverlay.Visibility = Visibility.Collapsed;
            else if (current != null) Start(Scan, e);
            else if (RepairPanel.IsVisible) LeaveRepair(this, e);
            else if (FilterBox.IsVisible && Search.Text.Length > 0) Search.Clear();
            else return;
            e.Handled = true;
            return;
        }

        if (mods == ModifierKeys.Control && key == Key.K)
        {
            if (CommandOverlay.IsVisible) CloseCommandPalette();
            else OpenCommandPalette(this, e);
            e.Handled = true;
            return;
        }

        if (CommandOverlay.IsVisible || HelpOverlay.IsVisible) return;

        if (key == Key.F1) Guide(this, e);
        else if (current != null || RepairPanel.IsVisible) return;
        else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.O) Audit(this, e);
        else if (mods == ModifierKeys.Control && key == Key.O) PickFile(this, e);
        else if (key == Key.F5 && Scan.IsEnabled && !e.IsRepeat) Start(Scan, e);
        else if (report == null) return;
        else if (mods == ModifierKeys.Control && key == Key.I && ViewDetail.IsVisible) ToggleDetail(this, e);
        else if (mods == ModifierKeys.Control && key == Key.F && FilterBox.IsVisible)
        { Search.Focus(); Search.SelectAll(); }
        else if (mods == ModifierKeys.Alt && currentTab == 2 && key == Key.Left) GoBack(this, e);
        else if (mods == ModifierKeys.Alt && currentTab == 2 && key == Key.Right) GoForward(this, e);
        else if (mods == ModifierKeys.Control && key is >= Key.D1 and <= Key.D8)
        {
            var button = Actions.Children.OfType<Button>().Where(b => b.IsVisible).ElementAtOrDefault(key - Key.D1);
            if (button != null) TabClick(button, e);
        }
        else return;
        e.Handled = true;
    }
}
