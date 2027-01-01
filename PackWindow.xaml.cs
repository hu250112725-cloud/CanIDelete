using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace CanIDelete;

public partial class PackWindow : Window
{
    readonly PackPlan plan;
    CancellationTokenSource? job;

    public PackWindow(MainWindow owner, PackPlan plan)
    {
        InitializeComponent();
        Owner = owner;
        this.plan = plan;
        Resources.MergedDictionaries.Add(owner.Resources);
        SourceInitialized += (_, _) => NativeChrome.TryApply(this,owner.dark,enableMica:false);
        Closing += (_,e) => { if (job != null) { e.Cancel = true; job.Cancel(); } };
        Files.ItemsSource = plan.Items;
        Limits.Text = $"Fuera del análisis: {plan.Outside}   ·   Ausentes o sin verificar: {plan.Missing}   ·   Excluidos: {plan.ExcludedCount}\n" +
            (plan.Absolute > 0 ? $"Hay {plan.Absolute} rutas absolutas que pueden fallar en otro equipo. " : "") +
            "Las referencias dinámicas y los formatos sin lector pueden requerir otros archivos.";
        Refresh();
    }

    void Refresh()
    {
        int count = plan.Items.Count(i => i.Include);
        Total.Text = $"{count:N0} de {plan.Items.Count:N0} archivos   ·   {Storage.Size(plan.Items.Where(i => i.Include).Sum(i => i.File.Length))} antes de comprimir";
        SaveButton.IsEnabled = count > 0;
        Toggle.Content = count == plan.Items.Count ? "Desmarcar todos" : "Marcar todos";
    }

    void UpdateCount(object sender, RoutedEventArgs e) => Refresh();
    void ToggleAll(object sender, RoutedEventArgs e)
    {
        bool value = plan.Items.Any(i => !i.Include);
        foreach (var i in plan.Items) i.Include = value;
        Files.Items.Refresh();
        Refresh();
    }

    void Cancel(object sender, RoutedEventArgs e) => Close();
    async void Save(object sender, RoutedEventArgs e)
    {
        if (job != null) return;
        var dialog = new SaveFileDialog { FileName = "Proyecto.zip", Filter = "Archivo ZIP|*.zip", DefaultExt = ".zip", OverwritePrompt = false, Title = "Crear un ZIP nuevo" };
        if (dialog.ShowDialog(this) != true) return;
        using var cts = job = new CancellationTokenSource();
        Files.IsEnabled = SaveButton.IsEnabled = Toggle.IsEnabled = false;
        Busy.Visibility = Visibility.Visible;
        Notice.Text = "Comprimiendo…";
        var progress = new Progress<string>(s => { if (job == cts) Notice.Text = s; });
        bool saved = false;
        try
        {
            await Task.Run(() => plan.Save(dialog.FileName,cts.Token,progress));
            saved = true;
        }
        catch (OperationCanceledException) { Notice.Text = "Creación cancelada."; }
        catch (Exception ex) { Notice.Text = ex.Message; Notice.ToolTip = ex.Message; }
        finally
        {
            Busy.Visibility = Visibility.Collapsed;
            Files.IsEnabled = SaveButton.IsEnabled = Toggle.IsEnabled = true;
            job = null;
        }
        if (saved) DialogResult = true;
    }
}
