using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CanIDelete;

public partial class MainWindow
{
    Entry? broken;
    RepairPlan? plan;
    string? chosen;
    int revision;

    void CloseRepair()
    {
        revision++;
        broken = null; plan = null; chosen = null;
        Inspector.Visibility = Visibility.Visible;
        RepairPanel.Visibility = Visibility.Collapsed;
        Options.Children.Clear();
    }
    void LeaveRepair(object sender, RoutedEventArgs e) { CloseRepair(); Animate(ContentArea); }
    void Locate(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: Entry item }) OpenRepair(item);
    }

    internal void OpenRepair(Entry item)
    {
        if (report == null) return;
        broken = item;
        Inspector.Visibility = Visibility.Collapsed;
        RepairPanel.Visibility = Visibility.Visible;
        Animate(RepairPanel);
        RepairSource.Text = "Documento  ·  " + ShortPath(item.Source);
        RepairSource.ToolTip = item.Source;
        PriorLink.Text = ShortPath(item.Destination);
        PriorLink.ToolTip = item.Destination;
        NextLink.Text = "Sin seleccionar";
        NextLink.ToolTip = null;
        Options.Children.Clear();
        Options.IsEnabled = Manual.IsEnabled = true;
        CopySuggested.Content = "Copiar ruta";
        CopySuggested.IsEnabled = SaveCopyButton.IsEnabled = false;
        SaveCopyButton.Visibility = RepairPlan.Supports(item.Source) ? Visibility.Visible : Visibility.Collapsed;
        SaveCopyButton.Content = "Crear copia corregida";
        RepairStatus.Text = "Selecciona un archivo local para comprobar la nueva ruta.";
        RepairStatus.SetResourceReference(ForegroundProperty, "Muted");
        var items = report.Candidates.Suggest(item.Destination, item.Source);
        SuggestionLabel.Text = items.Count == 0 ? "Sin coincidencias" : $"Sugerencias · {items.Count}";
        foreach (var candidate in items) AddCandidate(candidate, false);
        if (items.Count > 0) ((RadioButton)Options.Children[0]).IsChecked = true;
    }
    void AddCandidate(Candidate candidate, bool manual)
    {
        var name = new TextBlock { Text = ShortPath(candidate.Path), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        var reason = new TextBlock { Text = candidate.Reason, FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };
        reason.SetResourceReference(ForegroundProperty, "Muted");
        var text = new StackPanel();
        text.Children.Add(name); text.Children.Add(reason);
        var choice = new RadioButton
        {
            GroupName = "Targets",
            Content = text,
            ToolTip = candidate.Path,
            Style = (Style)FindResource("CandidateRow")
        };
        choice.SetResourceReference(ForegroundProperty, "Ink");
        choice.Checked += (_, _) => Choose(candidate.Path);
        if (manual)
        {
            Options.Children.Insert(0, choice);
            SuggestionLabel.Text = "Archivos disponibles";
            choice.IsChecked = true;
        }
        else Options.Children.Add(choice);
    }
    void BrowseSuggestion(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "Seleccionar archivo local", CheckFileExists = true, InitialDirectory = root };
        if (picker.ShowDialog(this) == true) AddCandidate(new(picker.FileName, "Elegido manualmente", false), true);
    }
    async void Choose(string path)
    {
        if (broken is not { } item) return;
        int id = ++revision;
        plan = null;
        chosen = path;
        RepairStatus.ToolTip = null;
        CopySuggested.Content = "Copiar ruta";
        NextLink.Text = ShortPath(path);
        NextLink.ToolTip = path;
        PriorLink.Text = ShortPath(item.Destination);
        SaveCopyButton.IsEnabled = false;
        CopySuggested.IsEnabled = true;
        RepairStatus.SetResourceReference(ForegroundProperty, "Muted");
        if (!RepairPlan.Supports(item.Source))
        {
            RepairStatus.Text = "Este formato se edita en su aplicación original. Copia la ruta y vuelve a enlazar el archivo allí.";
            return;
        }
        RepairStatus.Text = "Validando la nueva ruta…";
        try
        {
            var pending = await System.Threading.Tasks.Task.Run(() => RepairPlan.Preview(item.Source, item.Destination, path));
            if (revision != id) return;
            plan = pending;
            PriorLink.Text = pending.Before;
            NextLink.Text = pending.After;
            RepairStatus.Text = $"{pending.Count} {(pending.Count == 1 ? "enlace" : "enlaces · se muestra el primero")} · Se creará «{Path.GetFileName(pending.CopyPath)}» junto al original. El original quedará intacto.";
            RepairStatus.ToolTip = pending.CopyPath;
            SaveCopyButton.IsEnabled = true;
        }
        catch (Exception ex) { if (id == revision) RepairError(ex.Message); }
    }
    void RepairError(string message)
    {
        RepairStatus.SetResourceReference(ForegroundProperty, "Red");
        RepairStatus.Text = message;
        SaveCopyButton.IsEnabled = false;
    }
    void CopySuggestion(object sender, RoutedEventArgs e)
    {
        if (chosen == null) return;
        try { Clipboard.SetText(chosen); CopySuggested.Content = "Ruta copiada"; }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }
    void SaveRepair(object sender, RoutedEventArgs e)
    {
        if (plan == null) return;
        try
        {
            plan.SaveCopy();
            SaveCopyButton.IsEnabled = false;
            Options.IsEnabled = Manual.IsEnabled = false;
            SaveCopyButton.Content = "Copia creada";
            RepairStatus.SetResourceReference(ForegroundProperty, "Accent");
            RepairStatus.Text = $"Guardado · {ShortPath(plan.CopyPath)}. Vuelve a analizar para ver la copia. El enlace del original sigue roto.";
            plan = null;
        }
        catch (Exception ex) { RepairError(ex.Message); }
    }
}
