using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace CanIDelete;

public partial class CatalogWindow : Window
{
    readonly MainWindow host;
    internal bool RulesChanged { get; private set; }

    public CatalogWindow(MainWindow owner)
    {
        host = owner;
        InitializeComponent();
        Owner = owner;
        Resources.MergedDictionaries.Add(owner.Resources);
        SourceInitialized += (_, _) => NativeChrome.TryApply(this,owner.dark,enableMica:false);
        Reader.ItemsSource = ReaderProfiles.Options;
        Reader.SelectedIndex = 0;
        UpdateGroups();
        Loaded += (_, _) => Query.Focus();
    }
    void Changed(object sender, TextChangedEventArgs e) => UpdateGroups();

    void UpdateGroups()
    {
        var filter = Query.Text.Trim();
        var key = filter.Contains('.') && !filter.StartsWith('.') ? ExtendedCatalog.Extension(filter) : filter;
        var rows = FormatCatalog.Groups.ToList();
        rows.Add(new("Archivos reconocidos por nombre",string.Join(" ",ExtendedCatalog.Names.Keys),
            "Make, CMake, Docker, Ruby, Doxygen y Jenkins. Solo se examinan referencias locales estáticas."));
        foreach (var (ext,mode) in host.profiles)
            rows.Insert(0,new("Personalizada · " + ReaderProfiles.Options[mode],ext,"Puedes cambiar o quitar esta asociación desde el editor de extensiones."));
        if (filter.Length > 0)
        {
            var exact = rows.Where(g => g.Extensions.Split(' ').Contains(key,StringComparer.OrdinalIgnoreCase)).ToList();
            rows = exact.Count > 0 ? exact : rows.Where(g => g.Matches(filter)).ToList();
        }
        Placeholder.Visibility = filter.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Legend.Text = filter.Length == 0 ? $"{FormatCatalog.Extensions.Count} extensiones en {FormatCatalog.Groups.Count} grupos" :
            rows.Count == 0 ? "Sin coincidencias. Puedes añadir una extensión de texto." : rows.Count == 1 ? "1 grupo encontrado" : $"{rows.Count} grupos encontrados";
        ProfileSummary.Text = $"{ExtendedCatalog.Names.Count} archivos por nombre   ·   " +
            (host.profiles.Count == 1 ? "1 extensión propia" : $"{host.profiles.Count} extensiones propias");
        if (!ProfileBox.IsVisible) ToggleProfiles.Content = host.profiles.Count == 0 ? "Añadir extensión…" : "Editar extensiones…";
        Groups.ItemsSource = rows;
        if (rows.Count > 0) Groups.ScrollIntoView(rows[0]);
    }

    void ToggleCustom(object sender,RoutedEventArgs e)
    {
        if (ProfileBox.Visibility == Visibility.Visible)
        {
            ProfileBox.Visibility = Visibility.Collapsed;
            UpdateGroups();
            return;
        }
        string input = Query.Text.Trim().ToLowerInvariant();
        if (Groups.SelectedItem is FormatGroup selected && host.profiles.ContainsKey(selected.Extensions)) input = selected.Extensions;
        else if (input.Length > 0) input = input.Contains('.') ? ExtendedCatalog.Extension(input) : "." + input;
        CustomExt.Text = ReaderProfiles.Allowed(input) ? input : "";
        if (host.profiles.TryGetValue(CustomExt.Text,out string? mode)) Reader.SelectedValue = mode;
        ProfileBox.Visibility = Visibility.Visible;
        ToggleProfiles.Content = "Cerrar editor";
        CustomExt.Focus();
        CustomExt.SelectAll();
    }

    void Assign(object sender,RoutedEventArgs e) => Change(false);
    void Remove(object sender,RoutedEventArgs e) => Change(true);

    void Change(bool remove)
    {
        string ext = "." + CustomExt.Text.Trim().TrimStart('.').ToLowerInvariant();
        if (!ReaderProfiles.Allowed(ext))
        {
            ProfileFeedback.Text = FormatCatalog.Extensions.Contains(ext) ? "La extensión ya tiene lector integrado." : "Escribe una extensión sencilla, por ejemplo .miproyecto.";
            return;
        }
        var updated = new Dictionary<string,string>(host.profiles,StringComparer.OrdinalIgnoreCase);
        if (remove)
        {
            if (!updated.Remove(ext)) { ProfileFeedback.Text = "Esa extensión no tiene una regla personalizada."; return; }
        }
        else if (Reader.SelectedValue is string reader) updated[ext] = reader;
        else return;
        if (updated.Count > 256) { ProfileFeedback.Text = "Ya tienes 256 reglas. Quita una antes de continuar."; return; }
        try { host.SetProfiles(updated); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { ProfileFeedback.Text = "No se pudo guardar. " + ex.Message; return; }
        RulesChanged = true;
        Query.Text = remove ? "" : ext;
        ProfileFeedback.Text = remove ? "Regla eliminada para " + ext : $"Se leerá {ext} como {ReaderProfiles.Options[updated[ext]]}.";
        UpdateGroups();
    }
}

public partial class MainWindow
{
    static readonly string ProfileFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CanIDelete","lectores.json");
    internal Dictionary<string,string> profiles = new(StringComparer.OrdinalIgnoreCase);
    internal void SetProfiles(Dictionary<string,string> updated)
    {
        if (rememberTheme) ReaderProfiles.Save(ProfileFile,updated);
        profiles = updated;
    }
    void Catalog(object s, RoutedEventArgs e)
    {
        var window = new CatalogWindow(this);
        window.ShowDialog();
        if (!window.RulesChanged) return;
        if (report != null) Footnote.Text = "Lectores actualizados. Pulsa F5 para aplicarlos.";
    }
}
