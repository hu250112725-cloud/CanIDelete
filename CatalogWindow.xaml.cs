using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace CanIDelete;

public partial class CatalogWindow : Window
{
    public CatalogWindow(Window owner)
    {
        InitializeComponent();
        Owner = owner;
        Resources.MergedDictionaries.Add(owner.Resources);
        bool isDark = owner is MainWindow mw && mw.dark;
        SourceInitialized += (_, _) => NativeChrome.TryApply(this, isDark, enableMica: false);
        UpdateGroups();
        Loaded += (_, _) => Query.Focus();
    }
    void Changed(object sender, TextChangedEventArgs e) => UpdateGroups();
    void UpdateGroups()
    {
        var filter = Query.Text.Trim();
        var rows = FormatCatalog.Groups.Where(g => g.Matches(filter)).ToList();
        Placeholder.Visibility = filter.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Legend.Text = filter.Length == 0 ? $"{FormatCatalog.Extensions.Count} extensiones en {rows.Count} grupos" :
            rows.Count == 0 ? "Sin coincidencias. Prueba con la extensión." : rows.Count == 1 ? "1 grupo encontrado" : $"{rows.Count} grupos encontrados";
        Groups.ItemsSource = rows;
        if (rows.Count > 0) Groups.ScrollIntoView(rows[0]);
    }
}

public partial class MainWindow
{
    void Catalog(object s, RoutedEventArgs e) => new CatalogWindow(this).ShowDialog();
}
