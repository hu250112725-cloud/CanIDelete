using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace CanIDelete;

public partial class MainWindow
{
    int? requestedTab;
    CancellationTokenSource? duplicateJob, packJob;
    bool verificationStarted, unusedOnly, reviewOnly;
    string? category;
    string copyMessage = "";

    void ResetStorage()
    {
        duplicateJob?.Cancel();
        packJob?.Cancel();
        duplicateJob = packJob = null;
        verificationStarted = unusedOnly = reviewOnly = false;
        category = null;
        copyMessage = "";
        StorageBar.Visibility = Visibility.Collapsed;
        PackButton.Content = "Crear ZIP…";
        PackButton.IsEnabled = false;
    }

    void PickDuplicates(object sender, RoutedEventArgs e)
    {
        if (current != null) return;
        var dialog = new OpenFolderDialog { Title = "Buscar duplicados y referencias en esta carpeta" };
        if (dialog.ShowDialog(this) != true) return;
        SelectTarget(dialog.FolderName);
        SetRoot(target);
        requestedTab = 9;
        Start(sender,e);
    }

    void StorageClick(object sender, RoutedEventArgs e)
    {
        if (currentTab == 8) { unusedOnly = !unusedOnly; Render(8); }
        else if (currentTab == 10) Start(Scan,e);
        else if (duplicateJob != null) duplicateJob.Cancel();
        else if (report?.Duplicates == null) CheckCopies();
        else { reviewOnly = !reviewOnly; Render(9); }
    }

    async void CheckCopies()
    {
        if (report is not Report snapshot || duplicateJob != null) return;
        verificationStarted = true;
        using var cts = duplicateJob = new CancellationTokenSource();
        copyMessage = "Buscando archivos del mismo tamaño…";
        Badge9.Text = "…";
        Render(9);
        var progress = new Progress<string>(s =>
        {
            if (duplicateJob != cts) return;
            copyMessage = s;
            if (currentTab == 9) StorageNote.Text = s;
        });
        try
        {
            var result = await Task.Run(() => snapshot.VerifyCopies(cts.Token,progress));
            cts.Token.ThrowIfCancellationRequested();
            if (report == snapshot) snapshot.Duplicates = result;
        }
        catch (OperationCanceledException) { copyMessage = "Comparación cancelada. Puedes volver a intentarlo."; }
        catch (Exception ex) { copyMessage = "No se pudo comparar. " + ex.Message; }
        finally
        {
            if (duplicateJob == cts)
            {
                duplicateJob = null;
                Badge9.Text = snapshot.Duplicates?.Groups.Count.ToString("N0") ?? "";
                if (currentTab == 9) Render(9);
            }
        }
    }

    List<Entry> StorageRows(int tab)
    {
        var r = report!;
        SpaceChart.Visibility = SizeFilters.Visibility = tab == 8 ? Visibility.Visible : Visibility.Collapsed;
        CopyProgress.Visibility = tab == 9 && duplicateJob != null ? Visibility.Visible : Visibility.Collapsed;
        StorageAction.Visibility = Visibility.Visible;
        StorageNote.ToolTip = null;
        if (tab == 8)
        {
            StorageTitle.Text = $"{Storage.Size(r.TotalBytes)} en {r.Inventory.Count:N0} archivos";
            StorageNote.Text = $"Sin referencias detectadas en la búsqueda: {r.WithoutUsers:N0} archivos ({Storage.Size(r.UnusedBytes)}). Pueden tener otros usos.";
            StorageAction.Content = unusedOnly ? "Mostrar todos" : "Sin referencias";
            DrawSizes(r);
            return r.Inventory.Values.Where(f => (category == null || f.Category == category) && (!unusedOnly || r.UseCount(f.Path) == 0))
                .Select(f => new Entry(f.Path,"",f.Size + "   ·   " + f.Category)
                {
                    Bytes = f.Length, Uses = r.UseCount(f.Path), BadgeText = r.UseCount(f.Path) > 0 ? "En uso" : "Sin ref.",
                    BadgeTone = r.UseCount(f.Path) > 0 ? "success" : "neutral"
                }).ToList();
        }
        if (tab == 10)
        {
            StorageAction.Content = "Comparar ahora   F5";
            if (r.Delta is not Changes d)
            {
                StorageTitle.Text = "Primer análisis guardado en memoria";
                StorageNote.Text = "Vuelve a analizar la misma selección para comparar el tamaño y la fecha de modificación.";
                return [];
            }
            StorageTitle.Text = $"Nuevos: {d.Files.Count(f => f.Status == "Nuevo"):N0}    ·    Modificados: {d.Files.Count(f => f.Status == "Modificado"):N0}    ·    Ya no visibles: {d.Files.Count(f => f.Status == "Ya no visible"):N0}";
            StorageNote.Text = $"Enlaces rotos nuevos: {d.NewBroken:N0}. Ya no detectados: {d.GoneBroken:N0}. Un archivo puede dejar de verse por cambios de acceso.";
            return d.Files.OrderBy(f => f.Status).ThenByDescending(f => Math.Max(f.Length,f.Before))
                .Select(f => new Entry(f.Path,"",f.Status switch
                {
                    "Modificado" => $"{Storage.Size(f.Before)} → {Storage.Size(f.Length)}",
                    "Nuevo" => Storage.Size(f.Length),
                    _ => "Antes " + Storage.Size(f.Before)
                }) { BadgeText = f.Status, BadgeTone = f.Status == "Nuevo" ? "success" : f.Status == "Modificado" ? "neutral" : "warning" }).ToList();
        }
        if (r.Duplicates is not DuplicateResult result)
        {
            StorageTitle.Text = duplicateJob == null ? "Comparar por contenido" : "Verificando duplicados…";
            StorageNote.Text = copyMessage;
            StorageAction.Content = duplicateJob == null ? "Comparar" : "Cancelar";
            return [];
        }
        StorageTitle.Text = $"{result.Groups.Count:N0} {(result.Groups.Count == 1 ? "grupo" : "grupos")}    ·    {Storage.Size(result.ReviewBytes)} en copias para revisar";
        StorageNote.Text = "Se sugiere conservar toda copia con referencias y al menos una por grupo. Comprueba también los usos externos." +
            (result.Skipped.Count > 0 ? $" Omitidos al comparar: {result.Skipped.Count:N0}." : "");
        if (result.Skipped.Count > 0)
            StorageNote.ToolTip = string.Join(Environment.NewLine,result.Skipped.Take(30).Select(ShortPath));
        StorageAction.Content = reviewOnly ? "Ver grupos completos" : $"Solo para revisar  {result.ExtraCopies:N0}";
        if (result.ExtraCopies == 0) StorageAction.Visibility = Visibility.Collapsed;
        return result.Groups.SelectMany(g => g.Copies.Where(c => !reviewOnly || c.Review)
            .Select(c => new Entry(c.Path,"",$"Grupo {g.Number:00}    ·    {Storage.Size(g.Length)}")
            {
                BadgeText = c.Uses > 0 ? "En uso" : c.Review ? "Revisar" : "Conservar",
                BadgeTone = c.Uses > 0 ? "success" : c.Review ? "warning" : "neutral",
                Bytes = g.Length, Group = g.Number, Uses = c.Uses
            })).ToList();
    }

    void StorageEmpty(int tab)
    {
        (Hint.Text,Help.Text) = tab switch
        {
            8 => ("Sin archivos para estos filtros","Selecciona Todos o cambia el filtro de referencias."),
            9 when duplicateJob != null => ("Comparando las copias locales","Verificación SHA-256 y comparación byte a byte. Puedes seguir consultando las otras vistas."),
            9 when report?.Duplicates == null => ("Sin comparación completa","Pulsa Comparar para volver a intentarlo."),
            9 => ("Sin copias idénticas verificadas","Se omiten archivos vacíos, enlaces físicos y archivos que cambian durante la comprobación."),
            _ when report?.Delta == null => ("Compara dos análisis","Pulsa F5 después de un cambio en la carpeta. Las comparaciones duran hasta que cambies de selección."),
            _ => ("Sin cambios detectados","Coinciden las rutas, los tamaños y las fechas de modificación de ambos análisis.")
        };
    }

    void DrawSizes(Report r)
    {
        SpaceChart.ColumnDefinitions.Clear();
        SpaceChart.Children.Clear();
        SizeFilters.Children.Clear();
        void Filter(string? name, string caption, Brush? brush)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            if (brush != null) row.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new(2), Background = brush, Margin = new(0,0,6,0) });
            row.Children.Add(new TextBlock { Text = caption, FontSize = 12 });
            var button = new Button { Content = row, Padding = new(7,4,7,4), Margin = new(0,2,5,0), Style = (Style)FindResource("quiet") };
            button.SetResourceReference(BackgroundProperty, category == name ? "Soft" : "Paper");
            button.SetResourceReference(ForegroundProperty, category == name ? "Accent" : "Muted");
            button.Click += (_,_) => { category = name; Render(8); };
            SizeFilters.Children.Add(button);
        }
        Filter(null,"Todos",null);
        foreach (var slice in r.Sizes)
        {
            var color = slice.Category switch
            {
                "Diseño y 3D" => "#B35580", "Imágenes" => "#198D79", "Audio y vídeo" => "#AE6EDC", "Código" => "#4B70E4",
                "Documentos" => "#E28A34", "Instaladores" => "#DA586F", "Comprimidos" => "#219FBD",
                "Temporales y copias" => "#BA912D", _ => "#778699"
            };
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            string label = $"{slice.Category}  {Storage.Size(slice.Bytes)}";
            var band = new Border { Background = brush, ToolTip = $"{label}   ·   {slice.Count:N0} archivos",Margin = new(0,0,1,0) };
            Grid.SetColumn(band,SpaceChart.ColumnDefinitions.Count);
            SpaceChart.ColumnDefinitions.Add(new ColumnDefinition { Width = new((double)slice.Bytes / Math.Max(1,r.TotalBytes),GridUnitType.Star) });
            SpaceChart.Children.Add(band);
            Filter(slice.Category,label,brush);
        }
    }

    string[] SelectedPaths() => Rows.SelectedItems.Cast<Entry>().Select(i => i.Source).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    void DescribeSelection(Report r)
    {
        var files = SelectedPaths();
        var local = files.Where(r.Inventory.ContainsKey).Select(p => r.Inventory[p]).ToArray();
        DetailsName.Text = $"{files.Length:N0} rutas seleccionadas";
        DetailsType.Text = $"{local.Length:N0} en la carpeta  ·  {Storage.Size(local.Sum(f => f.Length))}";
        DetailIcon.Content = null;
        DetailsPath.Text = string.Join("\n", files.Take(4).Select(ShortPath));
        DetailsPath.ToolTip = null;
        RelationTitle.Text = "SELECCIÓN MÚLTIPLE";
        DetailsRelation.Text = "Copia las rutas con Ctrl+C o crea un ZIP con los archivos locales y sus dependencias.";
        DetailsRelation.ToolTip = null;
        CopyCaption.Text = "Copiar rutas";
        InspectMapButton.IsEnabled = AnalyzeItem.IsEnabled = RevealButton.IsEnabled = false;
    }

    async void DescribeFile(Report r, Entry item)
    {
        if (!r.Inventory.TryGetValue(item.Source,out var file)) return;
        DetailsType.Text = file.Size + "  ·  " + new DateTime(file.WrittenTicks,DateTimeKind.Utc).ToLocalTime().ToString("g");
        if (r.Users.TryGetValue(item.Source,out var users))
        {
            RelationTitle.Text = $"REFERENCIAS DETECTADAS  ·  {users.Count:N0}";
            DetailsRelation.Text = string.Join(Environment.NewLine,users.Take(4).Select(ShortPath));
            DetailsRelation.ToolTip = string.Join(Environment.NewLine,users.Take(30).Select(ShortPath));
        }
        else
        {
            RelationTitle.Text = "SIN REFERENCIAS DETECTADAS";
            DetailsRelation.Text = item.BadgeText == "Conservar" ? "Es la copia de referencia del grupo. Todas las copias tienen el mismo contenido." :
                "Podría ser un archivo principal o estar en uso fuera de esta carpeta.";
        }
        if (file.Length is <= 0 or > 12 * 1024 * 1024 || item.Kind is not ("PNG" or "JPG" or "JPEG" or "BMP" or "GIF")) return;
        using var cts = reading = new CancellationTokenSource();
        try
        {
            await Task.Delay(120,cts.Token);
            var bitmap = await Task.Run(() => LoadPreview(file,cts.Token));
            if (cts.IsCancellationRequested || r != report || bitmap == null) return;
            Miniature.Source = bitmap;
            Miniature.Visibility = Visibility.Visible;
        }
        catch (Exception) { /* Unreadable thumbnails never interrupt navigation. */ }
        finally { if (reading == cts) reading = null; }
    }

    static BitmapSource? LoadPreview(LocalFile file, CancellationToken token)
    {
        if (Scanner.Probe(file.Path) != true) return null;
        using var stream = new FileStream(file.Path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if (stream.Length != file.Length || File.GetLastWriteTimeUtc(stream.SafeFileHandle).Ticks != file.WrittenTicks) return null;
        var frame = BitmapFrame.Create(stream,BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
        if ((long)frame.PixelWidth * frame.PixelHeight > 24000000 || Math.Max(frame.PixelWidth,frame.PixelHeight) > 16000) return null;
        int w = frame.PixelWidth, h = frame.PixelHeight;
        token.ThrowIfCancellationRequested();
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        image.StreamSource = stream;
        if (h > w) image.DecodePixelHeight = Math.Min(h, 300);
        else image.DecodePixelWidth = Math.Min(w, 480);
        image.EndInit();
        image.Freeze();
        return image;
    }

    bool PackTarget => currentTab == 5 && report?.Inventory.ContainsKey(target) == true && Rows.SelectedItems.Count <= 1;

    void UpdatePackButton()
    {
        if (packJob != null) return;
        PackButton.Content = PackTarget ? "ZIP del archivo…" : "Crear ZIP…";
        PackButton.ToolTip = PackTarget
            ? "Revisar el archivo analizado y sus dependencias locales (Ctrl+Mayús+Z)"
            : "Revisar las filas seleccionadas y sus recursos locales (Ctrl+Mayús+Z)";
        PackButton.IsEnabled = PackTarget || (report != null && Rows.SelectedItems.Cast<Entry>().Any(e => report.Inventory.ContainsKey(e.Source)));
    }

    void Pack(object sender, RoutedEventArgs e) => PreparePack(PackTarget ? [target] : SelectedPaths());

    async void PreparePack(string[] files)
    {
        if (report is not Report r || packJob != null) return;
        if (files.Length == 0) return;
        using var cts = packJob = new CancellationTokenSource();
        PackButton.Content = "Preparando…";
        PackButton.IsEnabled = false;
        try
        {
            var plan = await Task.Run(() => PackPlan.Build(r,files,cts.Token));
            if (r != report || cts.IsCancellationRequested) return;
            if (plan.Items.Count == 0)
                MessageBox.Show(this,"Selecciona archivos locales accesibles. Se excluyen archivos ocultos, del sistema y nombres sensibles conocidos.","Crear ZIP");
            else if (new PackWindow(this,plan).ShowDialog() == true) Footnote.Text = "ZIP guardado. Los originales se conservan.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { MessageBox.Show(this,ex.Message,"Crear ZIP"); }
        finally
        {
            if (packJob == cts)
            {
                packJob = null;
                UpdatePackButton();
            }
        }
    }

    static void DemoCover(string path)
    {
        var canvas = new DrawingVisual();
        using (var dc = canvas.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(30,50,111),Color.FromRgb(68,99,213),40),null,new Rect(0,0,640,360));
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(255,191,100)),null,new Point(480,113),61,61);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(97,183,191)),null,new Point(190,382),400,190);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(20,104,118)),null,new Point(610,430),364,259);
            dc.DrawText(new FormattedText("Lumen",System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface("Segoe UI Semibold"),71,Brushes.White,1.0),new Point(39,44));
        }
        var source = new RenderTargetBitmap(640,360,96,96,PixelFormats.Pbgra32);
        source.Render(canvas);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(source));
        using var output = File.Open(path,FileMode.CreateNew);
        png.Save(output);
    }
}
