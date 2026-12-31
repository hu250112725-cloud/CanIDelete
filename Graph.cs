using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace CanIDelete;

public partial class MainWindow
{
    string? graphCenter;
    double zoom = 1;
    const double WidthNode = 224, HeightNode = 62, Pitch = 78;
    const int PageSize = 10;
    int page;
    readonly Stack<(string? Center, int Page)> graphHistory = new(), graphFuture = new();
    bool panning;
    Point panOrigin;
    double panOffsetX, panOffsetY;

    void Navigate(string? path)
    {
        if (target.Equals(path, StringComparison.OrdinalIgnoreCase)) path = null;
        if (string.Equals(graphCenter, path, StringComparison.OrdinalIgnoreCase)) return;
        graphHistory.Push((graphCenter, page));
        graphFuture.Clear();
        graphCenter = path;
        page = 0;
    }
    void GoBack(object s, RoutedEventArgs e)
    {
        if (!graphHistory.TryPop(out var state)) return;
        graphFuture.Push((graphCenter, page));
        (graphCenter, page) = state;
        DrawGraph();
    }
    void GoForward(object s, RoutedEventArgs e)
    {
        if (!graphFuture.TryPop(out var state)) return;
        graphHistory.Push((graphCenter, page));
        (graphCenter, page) = state;
        DrawGraph();
    }
    void PageBack(object s, RoutedEventArgs e) { page--; DrawGraph(); }
    void PageNext(object s, RoutedEventArgs e) { page++; DrawGraph(); }
    void FocusSource(object sender, RoutedEventArgs e)
    {
        Navigate(((Entry)((Button)sender).DataContext).Source);
        Render(2);
    }
    void ResetGraph(object s, RoutedEventArgs e) { Navigate(null); page = 0; zoom = 1; DrawGraph(); }
    void ZoomIn(object s, RoutedEventArgs e) => Scale(1.16);
    void ZoomOut(object s, RoutedEventArgs e) => Scale(1 / 1.16);

    void GraphWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            Scale(e.Delta > 0 ? 1.12 : 1 / 1.12);
            e.Handled = true;
        }
    }

    void GraphPanStart(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep)
        {
            for (var cur = dep; cur != null; cur = VisualTreeHelper.GetParent(cur))
                if (cur is Button) return;
        }
        panning = true;
        panOrigin = e.GetPosition(GraphScroll);
        panOffsetX = GraphScroll.HorizontalOffset;
        panOffsetY = GraphScroll.VerticalOffset;
        GraphScroll.Cursor = Cursors.ScrollAll;
        GraphScroll.CaptureMouse();
    }

    void GraphPanMove(object sender, MouseEventArgs e)
    {
        if (!panning) return;
        var pos = e.GetPosition(GraphScroll);
        GraphScroll.ScrollToHorizontalOffset(panOffsetX - (pos.X - panOrigin.X));
        GraphScroll.ScrollToVerticalOffset(panOffsetY - (pos.Y - panOrigin.Y));
    }

    void GraphPanEnd(object sender, MouseButtonEventArgs e)
    {
        if (!panning) return;
        panning = false;
        GraphScroll.Cursor = Cursors.Arrow;
        GraphScroll.ReleaseMouseCapture();
    }

    void FitGraph(object s, RoutedEventArgs e)
    {
        GraphScroll.UpdateLayout();
        if (Plot.Width <= 0 || Plot.Height <= 0 || double.IsNaN(Plot.Width)) return;
        double padX = Math.Max(80, GraphScroll.ViewportWidth - 56);
        double padY = Math.Max(80, GraphScroll.ViewportHeight - 96);
        zoom = Math.Min(1.12, Math.Min(padX / Plot.Width, padY / Plot.Height));
        Scale(1);
    }
    void Scale(double factor)
    {
        zoom = Math.Clamp(zoom * factor, .35, 2);
        Plot.LayoutTransform = new ScaleTransform(zoom, zoom);
        ZoomText.Text = $"{zoom:P0}";
    }

    void DrawGraph()
    {
        if (report == null) return;
        Plot.Children.Clear();
        var center = graphCenter ?? (report.IsAudit ? report.Contents.FirstOrDefault()?.Source : null) ?? target;
        bool InFocus(string path) => graphCenter == null && !report.IsAudit ? report.Contains(path) : path.Equals(center, StringComparison.OrdinalIgnoreCase);
        var incoming = report.Edges.Where(e => !InFocus(e.Source) && InFocus(e.Destination))
            .Select(e => e.Source).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var outgoing = report.Edges.Where(e => InFocus(e.Source) && !InFocus(e.Destination))
            .DistinctBy(e => e.Destination, StringComparer.OrdinalIgnoreCase).ToArray();
        var repeated = incoming.Concat(outgoing.Select(e => e.Destination))
            .GroupBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Label(string path, string role)
        {
            if (!repeated.Contains(Path.GetFileName(path))) return role;
            string parent = Path.GetDirectoryName(path) ?? "";
            string location = parent.Equals(root, StringComparison.OrdinalIgnoreCase) ? "Raíz" : ShortPath(parent);
            return role + " · " + location;
        }
        int total = incoming.Length + outgoing.Length;
        GraphLabel.Text = total == 0 ? "Sin conexiones externas" : $"{incoming.Length} entrantes · {outgoing.Length} salientes";
        GraphBack.IsEnabled = graphHistory.Count > 0;
        GraphForward.IsEnabled = graphFuture.Count > 0;
        int pages = Math.Max(1, (Math.Max(incoming.Length, outgoing.Length) + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 0, pages - 1);
        Pages.Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed;
        PageText.Text = $"{page + 1} / {pages}";
        PrevPage.IsEnabled = page > 0;
        NextPage.IsEnabled = page < pages - 1;
        incoming = incoming.Skip(page * PageSize).Take(PageSize).ToArray();
        outgoing = outgoing.Skip(page * PageSize).Take(PageSize).ToArray();
        int count = Math.Max(2, Math.Max(incoming.Length, outgoing.Length));
        Plot.Width = incoming.Length > 0 && outgoing.Length > 0 ? 860 : total == 0 ? 280 : 620;
        Plot.Height = count * Pitch + 96;
        double mid = Plot.Height / 2;
        double x = outgoing.Length == 0 ? Plot.Width - 28 - WidthNode : incoming.Length == 0 ? 28 : Plot.Width / 2 - WidthNode / 2;

        var peripheralNodes = new List<(Button Node, System.Windows.Shapes.Path Edge, bool Broken)>();

        for (int i = 0; i < incoming.Length; i++)
        {
            double y = mid + (i - (incoming.Length - 1) / 2d) * Pitch;
            var edge = Connect(28 + WidthNode, y, x, mid, broken: false);
            var btn = Node(incoming[i], 28, y, Label(incoming[i], "Origen"), center: false);
            peripheralNodes.Add((btn, edge, false));
        }
        for (int i = 0; i < outgoing.Length; i++)
        {
            var item = outgoing[i];
            double y = mid + (i - (outgoing.Length - 1) / 2d) * Pitch;
            double right = Plot.Width - 28 - WidthNode;
            bool isBroken = item.Exists == false;
            var edge = Connect(x + WidthNode, mid, right, y, broken: isBroken);
            var btn = Node(item.Destination, right, y, item.Exists switch { false => "Roto", null => "Sin verificar", _ => Label(item.Destination, "Destino") }, center: false);
            peripheralNodes.Add((btn, edge, isBroken));
        }
        Node(center, x, mid, graphCenter == null ? "En revisión" : "En el mapa", center: true);

        // Hover Focus: spotlight hovered node & its edge, dim unrelated nodes/edges
        foreach (var entry in peripheralNodes)
        {
            entry.Node.MouseEnter += (_, _) =>
            {
                foreach (var other in peripheralNodes)
                {
                    bool same = other.Node == entry.Node;
                    other.Node.Opacity = same ? 1.0 : 0.34;
                    other.Edge.Opacity = same ? 1.0 : 0.22;
                    other.Edge.StrokeThickness = same ? 2.4 : 1.6;
                    other.Edge.SetResourceReference(Shape.StrokeProperty, same ? (other.Broken ? "Red" : "Accent") : (other.Broken ? "Red" : "BorderStrong"));
                }
            };
            entry.Node.MouseLeave += (_, _) =>
            {
                foreach (var other in peripheralNodes)
                {
                    other.Node.Opacity = 1.0;
                    other.Edge.Opacity = 0.85;
                    other.Edge.StrokeThickness = 1.65;
                    other.Edge.SetResourceReference(Shape.StrokeProperty, other.Broken ? "Red" : "Accent");
                }
            };
        }

        Scale(1);
        GraphScroll.UpdateLayout();
        if (zoom == 1 && GraphScroll.ViewportHeight > 0 && Plot.Height > GraphScroll.ViewportHeight)
        {
            zoom = Math.Max(.74, (GraphScroll.ViewportHeight - 36) / Plot.Height);
            Scale(1);
            GraphScroll.UpdateLayout();
        }
        GraphScroll.ScrollToHorizontalOffset(Math.Max(0, GraphScroll.ScrollableWidth / 2));
        GraphScroll.ScrollToVerticalOffset(Math.Max(0, GraphScroll.ScrollableHeight / 2));
    }

    Button Node(string path, double x, double y, string label, bool center = false)
    {
        string name = Path.GetFileName(path);
        bool isBroken = label == "Roto";
        var node = new Button
        {
            Width = WidthNode,
            Height = HeightNode,
            ToolTip = path,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };

        var host = new Grid();
        var shadow = new Border { CornerRadius = new CornerRadius(10) };
        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(center ? 1.5 : 1),
            Padding = new Thickness(center ? 10 : 11, 8, 12, 8)
        };

        if (center)
        {
            shadow.SetResourceReference(Border.BackgroundProperty, "Soft");
            shadow.Effect = new DropShadowEffect
            {
                BlurRadius = 18,
                ShadowDepth = 2,
                Opacity = dark ? 0.34 : 0.16,
                Color = (Color)ColorConverter.ConvertFromString(dark ? "#5C85FF" : "#2F5CE0")
            };
            card.SetResourceReference(Border.BackgroundProperty, "Soft");
            card.SetResourceReference(Border.BorderBrushProperty, "Accent");
            host.Children.Add(shadow);
        }
        else
        {
            card.SetResourceReference(Border.BackgroundProperty, "SurfaceElevated");
            card.SetResourceReference(Border.BorderBrushProperty, isBroken ? "Red" : "Line");
            if (!dark)
            {
                shadow.SetResourceReference(Border.BackgroundProperty, "SurfaceElevated");
                shadow.Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.06, Color = Colors.Black };
                host.Children.Add(shadow);
            }
        }

        var inner = new StackPanel { Width = WidthNode - 82, VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock
        {
            Text = name.Length == 0 ? path : name,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold
        };
        title.SetResourceReference(ForegroundProperty, "Ink");

        var caption = new TextBlock
        {
            Text = label,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontSize = 11.5,
            FontWeight = center || isBroken ? FontWeights.SemiBold : FontWeights.Normal,
            Margin = new Thickness(0, 2, 0, 0)
        };
        caption.SetResourceReference(ForegroundProperty, center ? "Accent" : isBroken ? "Red" : "Muted");

        var stack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (center)
        {
            var bar = new Border { Width = 3, Height = 30, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            bar.SetResourceReference(Border.BackgroundProperty, "Accent");
            stack.Children.Add(bar);
        }

        var icon = IconFor(new(path, "", ""), width: 44, height: 24);
        icon.Margin = new Thickness(0, 0, 9, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        stack.Children.Add(icon);

        inner.Children.Add(title);
        inner.Children.Add(caption);
        stack.Children.Add(inner);
        card.Child = stack;
        host.Children.Add(card);

        // Clean button template so our precision card is rendered edge-to-edge with crisp ClearType text
        var tpl = new ControlTemplate(typeof(Button));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        tpl.VisualTree = presenter;
        node.Template = tpl;
        node.Content = host;

        string shortPath = root == demoRoot ? ShortPath(path) : Compact(path);
        System.Windows.Automation.AutomationProperties.SetName(node, shortPath + " · " + label);
        node.Click += (_, _) => { Navigate(path); DrawGraph(); Animate(Plot); };
        Canvas.SetLeft(node, x);
        Canvas.SetTop(node, y - HeightNode / 2);
        Plot.Children.Add(node);
        return node;
    }

    System.Windows.Shapes.Path Connect(double a, double y, double b, double z, bool broken)
    {
        var path = new System.Windows.Shapes.Path
        {
            StrokeThickness = 1.65,
            Opacity = 0.85,
            IsHitTestVisible = false,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        if (broken) path.StrokeDashArray = [5, 4];
        path.SetResourceReference(Shape.StrokeProperty, broken ? "Red" : "Accent");
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(a, y), false, false);
            c.BezierTo(new Point((a + b) / 2, y), new Point((a + b) / 2, z), new Point(b, z), true, false);
            c.BeginFigure(new Point(b - 6.5, z - 4), false, false);
            c.LineTo(new Point(b, z), true, false);
            c.LineTo(new Point(b - 6.5, z + 4), true, false);
        }
        g.Freeze();
        path.Data = g;
        Plot.Children.Add(path);
        return path;
    }
}
