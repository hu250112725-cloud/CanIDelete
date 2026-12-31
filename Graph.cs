using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace CanIDelete;

public partial class MainWindow
{
    string? graphCenter;
    double zoom = 1;
    const double WidthNode = 172, Pitch = 80;
    void FocusSource(object sender, RoutedEventArgs e)
    {
        graphCenter = ((Entry)((Button)sender).DataContext).Source;
        Render(2);
    }
    void ResetGraph(object s, RoutedEventArgs e) { graphCenter = null; zoom = 1; DrawGraph(); }
    void ZoomIn(object s, RoutedEventArgs e) => Scale(1.18);
    void ZoomOut(object s, RoutedEventArgs e) => Scale(1 / 1.18);
    void Scale(double factor)
    {
        zoom = Math.Clamp(zoom * factor, .45, 2);
        Plot.LayoutTransform = new ScaleTransform(zoom, zoom);
    }
    void DrawGraph()
    {
        if (report == null) return;
        Plot.Children.Clear();
        var center = graphCenter ?? target;
        bool InFocus(string path) => graphCenter == null ? report.Contains(path) : path.Equals(center, StringComparison.OrdinalIgnoreCase);
        var incoming = report.Edges.Where(e => !InFocus(e.Source) && InFocus(e.Destination))
            .Select(e => e.Source).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var outgoing = report.Edges.Where(e => InFocus(e.Source) && !InFocus(e.Destination))
            .DistinctBy(e => e.Destination, StringComparer.OrdinalIgnoreCase).ToArray();
        int total = incoming.Length + outgoing.Length;
        GraphLabel.Text = total == 0 ? "Sin conexiones externas en el análisis" : $"{incoming.Length} entrantes  ·  {outgoing.Length} salientes  ·  Pulsa un nodo";
        const int cap = 60;
        if (incoming.Length > cap || outgoing.Length > cap) GraphLabel.Text += " (máx. 60 por lado)";
        int count = Math.Min(cap, Math.Max(2, Math.Max(incoming.Length, outgoing.Length)));
        Plot.Width = incoming.Length > 0 && outgoing.Length > 0 ? 646 : total == 0 ? 200 : 452;
        Plot.Height = count * Pitch + 32;
        double mid = Plot.Height / 2;
        double x = outgoing.Length == 0 ? Plot.Width - 14 - WidthNode : incoming.Length == 0 ? 14 : Plot.Width / 2 - WidthNode / 2;
        for (int i = 0; i < Math.Min(cap, incoming.Length); i++)
        {
            double y = mid + (i - (Math.Min(cap, incoming.Length) - 1) / 2d) * Pitch;
            Connect(14 + WidthNode, y, x, mid);
            Node(incoming[i], 14, y, "Origen");
        }
        for (int i = 0; i < Math.Min(cap, outgoing.Length); i++)
        {
            var item = outgoing[i];
            double y = mid + (i - (Math.Min(cap, outgoing.Length) - 1) / 2d) * Pitch;
            double right = Plot.Width - 14 - WidthNode;
            Connect(x + WidthNode, mid, right, y);
            Node(item.Destination, right, y, item.Exists switch { false => "Roto", null => "Sin verificar", _ => "Destino" });
        }
        Node(center, x, mid, "Selección", true);
        Scale(1);
        GraphScroll.UpdateLayout();
        GraphScroll.ScrollToHorizontalOffset(Math.Max(0, GraphScroll.ScrollableWidth / 2));
        GraphScroll.ScrollToVerticalOffset(Math.Max(0, GraphScroll.ScrollableHeight / 2));
    }
    void Node(string path, double x, double y, string label, bool center = false)
    {
        string name = Path.GetFileName(path);
        var node = new Button { Width = WidthNode, Height = 62, ToolTip = path, Padding = new Thickness(8, 4, 8, 4) };
        var inner = new StackPanel { Width = WidthNode - 21 };
        var title = new TextBlock { Text = name.Length == 0 ? path : name, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, TextAlignment = TextAlignment.Center };
        var caption = new TextBlock { Text = label, FontSize = 12, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
        if (center) { node.Background = new SolidColorBrush(Color.FromRgb(80, 70, 223)); node.Foreground = Brushes.White; }
        else
        {
            node.SetResourceReference(BackgroundProperty, "Paper");
            caption.SetResourceReference(ForegroundProperty, label == "Roto" ? "Red" : "Accent");
        }
        inner.Children.Add(title); inner.Children.Add(caption); node.Content = inner;
        node.Click += (_, _) => { graphCenter = path; DrawGraph(); Animate(Plot); };
        Canvas.SetLeft(node, x); Canvas.SetTop(node, y - 31);
        Plot.Children.Add(node);
    }
    void Connect(double a, double y, double b, double z)
    {
        var path = new System.Windows.Shapes.Path { StrokeThickness = 1.7, IsHitTestVisible = false };
        path.SetResourceReference(Shape.StrokeProperty, "Accent");
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(a, y), false, false);
            c.BezierTo(new Point((a + b) / 2, y), new Point((a + b) / 2, z), new Point(b, z), true, false);
            c.BeginFigure(new Point(b - 6, z - 4), false, false);
            c.LineTo(new Point(b, z), true, false); c.LineTo(new Point(b - 6, z + 4), true, false);
        }
        path.Data = g; Plot.Children.Add(path);
    }
}
