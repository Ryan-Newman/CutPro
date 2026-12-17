using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace CutPro;

/// <summary>Effect Controls → Node Comp + Window ▸ Node Comp… editor (partial MainWindow).</summary>
public partial class MainWindow
{
    Window? nodeCompWin;
    string? nodeCompClipId;
    string? nodeCompSelected;
    string? nodeDragId;
    Point nodeDragOrigin;
    double nodeDragStartX, nodeDragStartY;
    string? wireFromId;
    Canvas? nodeCanvas;
    StackPanel? nodeInspector;
    TextBlock? nodeStatus;

    void BuildNodeCompInspector(Clip c)
    {
        if (c.Kind is not (ClipKind.Video or ClipKind.Image or ClipKind.Adjustment)) return;
        Group("Node Comp");
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
        var en = new CheckBox
        {
            Content = "Enable node graph",
            IsChecked = c.Comp is { Enabled: true },
            VerticalAlignment = VerticalAlignment.Center,
        };
        en.SetResourceReference(ForegroundProperty, "B.Fg");
        en.Click += (_, _) =>
        {
            bool on = en.IsChecked == true;
            ed.Edit(() =>
            {
                foreach (var x in SelectedClips(t => t.Kind is ClipKind.Video or ClipKind.Image or ClipKind.Adjustment))
                {
                    if (on) { x.Comp ??= NodeComp.Default(); x.Comp.Enabled = true; }
                    else if (x.Comp != null) x.Comp.Enabled = false;
                }
            }, on ? "Enable Node Comp" : "Disable Node Comp");
            BuildInspector(); Pv.Sync(ed.Time, false);
        };
        DockPanel.SetDock(en, Dock.Left);
        row.Children.Add(en);
        var open = new Button { Content = "Edit…", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
        open.SetResourceReference(StyleProperty, "Flat");
        open.Click += (_, _) => OpenNodeComp(c);
        row.Children.Add(open);
        Inspector.Children.Add(row);
        if (c.Comp != null)
        {
            int n = c.Comp.Nodes.Count, wires = c.Comp.Links.Count;
            Inspector.Children.Add(new TextBlock
            {
                Text = NodeComp.Active(c.Comp)
                    ? $"{n} nodes, {wires} wires — applied in preview and export"
                    : $"{n} nodes saved (disabled)",
                Foreground = Dim, FontSize = 11, TextWrapping = TextWrapping.Wrap,
            });
        }
    }

    void OpenNodeComp(Clip? clip = null)
    {
        clip ??= ed.Selected;
        if (clip == null || clip.Kind is ClipKind.Audio or ClipKind.Text)
        {
            Alert.Show(this, "Select a video or image clip to edit its node graph.", "Node Comp", AlertKind.Info);
            return;
        }
        if (clip.Comp == null)
            ed.Edit(() => { clip.Comp = NodeComp.Default(); }, "Add Node Comp");
        nodeCompClipId = clip.Id;
        nodeCompSelected = clip.Comp!.Nodes.FirstOrDefault(n => n.Kind == CompNodeKind.MediaIn)?.Id;
        if (nodeCompWin != null) { RefreshNodeCompUi(); nodeCompWin.Activate(); return; }

        var w = new Window
        {
            Title = "Node Comp", Width = 920, Height = 560, MinWidth = 640, MinHeight = 400,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.CanResizeWithGrip,
            Owner = IsLoaded ? this : null,
            WindowStartupLocation = IsLoaded ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        w.SetResourceReference(Window.BackgroundProperty, "B.Popup.Bg");
        w.SetResourceReference(Window.ForegroundProperty, "B.Fg");
        WindowChrome.SetWindowChrome(w, new WindowChrome
        {
            CaptionHeight = 36, GlassFrameThickness = new Thickness(-1),
            ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false,
        });
        nodeCompWin = w;
        w.Closed += (_, _) => { nodeCompWin = null; nodeCanvas = null; nodeInspector = null; nodeStatus = null; };

        var root = new DockPanel(); w.Content = root;
        var title = new DockPanel { Height = 36 };
        DockPanel.SetDock(title, Dock.Top);
        title.SetResourceReference(Panel.BackgroundProperty, "B.Surf.Title");
        var close = new Button { Content = "\uE8BB", Width = 40 };
        close.SetResourceReference(StyleProperty, "Icon");
        close.Click += (_, _) => w.Close();
        DockPanel.SetDock(close, Dock.Right);
        title.Children.Add(close);
        title.Children.Add(new TextBlock
        {
            Text = "Node Comp", FontWeight = FontWeights.SemiBold, FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0),
        });
        root.Children.Add(title);

        var tools = new WrapPanel { Margin = new Thickness(10, 8, 10, 4) };
        DockPanel.SetDock(tools, Dock.Top);
        foreach (var (kind, name, tip) in NodeComp.Catalog)
        {
            if (kind is CompNodeKind.MediaIn or CompNodeKind.MediaOut) continue;
            var k = kind;
            var btn = new Button { Content = "+ " + name, Margin = new Thickness(0, 0, 6, 4), Padding = new Thickness(8, 3, 8, 3), ToolTip = tip };
            btn.SetResourceReference(StyleProperty, "Flat");
            btn.Click += (_, _) =>
            {
                if (NodeCompClip() is not { } c || c.Comp == null) return;
                ed.Edit(() =>
                {
                    var n = NodeComp.AddNode(c.Comp, k, 160 + c.Comp.Nodes.Count * 12, 80 + c.Comp.Nodes.Count * 8);
                    nodeCompSelected = n.Id;
                }, "Add " + name);
                RefreshNodeCompUi(); Pv.Sync(ed.Time, false); BuildInspector();
            };
            tools.Children.Add(btn);
        }
        var del = new Button { Content = "Delete node", Margin = new Thickness(8, 0, 0, 4), Padding = new Thickness(8, 3, 8, 3) };
        del.SetResourceReference(StyleProperty, "Flat");
        del.Click += (_, _) =>
        {
            if (NodeCompClip() is not { } c || c.Comp == null || nodeCompSelected == null) return;
            var id = nodeCompSelected;
            ed.Edit(() => NodeComp.RemoveNode(c.Comp, id), "Delete node");
            nodeCompSelected = c.Comp.Nodes.FirstOrDefault()?.Id;
            RefreshNodeCompUi(); Pv.Sync(ed.Time, false); BuildInspector();
        };
        tools.Children.Add(del);
        var reset = new Button { Content = "Reset graph", Margin = new Thickness(6, 0, 0, 4), Padding = new Thickness(8, 3, 8, 3), ToolTip = "MediaIn → MediaOut" };
        reset.SetResourceReference(StyleProperty, "Flat");
        reset.Click += (_, _) =>
        {
            if (NodeCompClip() is not { } c) return;
            ed.Edit(() => { c.Comp = NodeComp.Default(); c.Comp.Enabled = true; }, "Reset Node Comp");
            nodeCompSelected = c.Comp!.Nodes.First(n => n.Kind == CompNodeKind.MediaIn).Id;
            RefreshNodeCompUi(); Pv.Sync(ed.Time, false); BuildInspector();
        };
        tools.Children.Add(reset);
        root.Children.Add(tools);

        nodeStatus = new TextBlock { Margin = new Thickness(12, 0, 12, 6), FontSize = 11, Opacity = 0.8, TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(nodeStatus, Dock.Bottom);
        root.Children.Add(nodeStatus);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition());
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        nodeCanvas = new Canvas { Width = 1400, Height = 900, Background = Brushes.Transparent };
        nodeCanvas.MouseLeftButtonDown += NodeCanvas_Down;
        nodeCanvas.MouseMove += NodeCanvas_Move;
        nodeCanvas.MouseLeftButtonUp += NodeCanvas_Up;
        scroll.Content = nodeCanvas;
        Grid.SetColumn(scroll, 0);
        body.Children.Add(scroll);
        nodeInspector = new StackPanel { Margin = new Thickness(10, 4, 12, 8) };
        var inspScroll = new ScrollViewer { Content = nodeInspector, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(inspScroll, 1);
        body.Children.Add(inspScroll);
        root.Children.Add(body);

        RefreshNodeCompUi();
        w.Show();
    }

    Clip? NodeCompClip() => nodeCompClipId == null ? null : ed.Clips.FirstOrDefault(c => c.Id == nodeCompClipId);

    void RefreshNodeCompUi()
    {
        if (nodeCanvas == null || nodeInspector == null) return;
        var c = NodeCompClip();
        if (c?.Comp == null) { nodeCanvas.Children.Clear(); nodeInspector.Children.Clear(); return; }
        var g = c.Comp;
        nodeCanvas.Children.Clear();

        // wires
        foreach (var link in g.Links)
        {
            var from = g.Nodes.FirstOrDefault(n => n.Id == link.From);
            var to = g.Nodes.FirstOrDefault(n => n.Id == link.To);
            if (from == null || to == null) continue;
            var (fx, fy) = PortPos(from, link.FromPort, true);
            var (tx, ty) = PortPos(to, link.ToPort, false);
            var line = new System.Windows.Shapes.Path
            {
                StrokeThickness = 2, Data = WireGeom(fx, fy, tx, ty), IsHitTestVisible = false,
            };
            line.SetResourceReference(Shape.StrokeProperty, "B.Accent");
            nodeCanvas.Children.Add(line);
        }

        foreach (var n in g.Nodes)
        {
            var card = new Border
            {
                Width = 132, MinHeight = 56, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 6, 8, 8),
                Tag = n.Id, Cursor = Cursors.SizeAll,
            };
            card.SetResourceReference(Border.BackgroundProperty, n.Id == nodeCompSelected ? "B.Selected" : "B.Panel.Bg");
            card.SetResourceReference(Border.BorderBrushProperty, n.Id == nodeCompSelected ? "B.Accent" : "B.Divider");
            card.BorderThickness = new Thickness(n.Id == nodeCompSelected ? 1.5 : 1);
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = NodeComp.Name(n.Kind), FontWeight = FontWeights.SemiBold, FontSize = 12 });
            string sub = n.Kind switch
            {
                CompNodeKind.BrightnessContrast => $"B {n.Amount:0.#}  C {n.Contrast:0.#}",
                CompNodeKind.Blur => $"Radius {n.Amount:0.#}",
                CompNodeKind.Merge => $"Opacity {n.Amount:0.#}",
                CompNodeKind.Solid => n.Color,
                _ => "",
            };
            if (sub != "") stack.Children.Add(new TextBlock { Text = sub, FontSize = 10, Opacity = 0.75 });
            // ports
            var ports = new Canvas { Height = 18, Margin = new Thickness(0, 4, 0, 0) };
            foreach (var p in NodeComp.InPorts(n.Kind))
            {
                var dot = PortDot(n, p, false);
                Canvas.SetLeft(dot, p == "bg" ? 70 : 8); Canvas.SetTop(dot, 2);
                ports.Children.Add(dot);
                ports.Children.Add(new TextBlock { Text = p, FontSize = 9, Opacity = 0.7, Margin = new Thickness(p == "bg" ? 82 : 20, 1, 0, 0) });
            }
            foreach (var p in NodeComp.OutPorts(n.Kind))
            {
                var dot = PortDot(n, p, true);
                Canvas.SetLeft(dot, 110); Canvas.SetTop(dot, 2);
                ports.Children.Add(dot);
            }
            stack.Children.Add(ports);
            card.Child = stack;
            Canvas.SetLeft(card, n.X); Canvas.SetTop(card, n.Y);
            card.MouseLeftButtonDown += (s, e) =>
            {
                nodeCompSelected = n.Id;
                nodeDragId = n.Id;
                nodeDragOrigin = e.GetPosition(nodeCanvas);
                nodeDragStartX = n.X; nodeDragStartY = n.Y;
                ((UIElement)s!).CaptureMouse();
                e.Handled = true;
                RefreshNodeCompUi();
            };
            nodeCanvas.Children.Add(card);
        }

        nodeInspector.Children.Clear();
        var sel = g.Nodes.FirstOrDefault(n => n.Id == nodeCompSelected);
        nodeInspector.Children.Add(new TextBlock { Text = "NODE", FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        if (sel == null)
        {
            nodeInspector.Children.Add(new TextBlock { Text = "Select a node.", Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        }
        else
        {
            nodeInspector.Children.Add(new TextBlock { Text = NodeComp.Name(sel.Kind), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            string selId = sel.Id;
            void Slider(string label, double min, double max, double val, Action<CompNode, double> set)
            {
                nodeInspector.Children.Add(new TextBlock { Text = label, FontSize = 11, Opacity = 0.8, Margin = new Thickness(0, 6, 0, 0) });
                var sl = new Slider { Minimum = min, Maximum = max, Value = val, Margin = new Thickness(0, 2, 0, 0) };
                sl.ValueChanged += (_, _) =>
                {
                    if (NodeCompClip()?.Comp?.Nodes.FirstOrDefault(x => x.Id == selId) is not { } node) return;
                    set(node, sl.Value);
                    ed.Touch();
                    Pv.Sync(ed.Time, false);
                };
                nodeInspector.Children.Add(sl);
            }
            if (sel.Kind == CompNodeKind.BrightnessContrast)
            {
                Slider("Brightness", -100, 100, sel.Amount, (n, v) => n.Amount = v);
                Slider("Contrast", -100, 100, sel.Contrast, (n, v) => n.Contrast = v);
            }
            else if (sel.Kind == CompNodeKind.Blur)
                Slider("Radius", 0, 100, sel.Amount, (n, v) => n.Amount = v);
            else if (sel.Kind == CompNodeKind.Merge)
                Slider("Opacity", 0, 100, sel.Amount != 0 ? sel.Amount : 100, (n, v) => n.Amount = v);
            else if (sel.Kind == CompNodeKind.Solid)
            {
                Slider("Opacity", 0, 100, sel.Opacity, (n, v) => n.Opacity = v);
                nodeInspector.Children.Add(new TextBlock { Text = "Colour", FontSize = 11, Opacity = 0.8, Margin = new Thickness(0, 8, 0, 2) });
                var tb = new TextBox { Text = sel.Color, Margin = new Thickness(0, 0, 0, 4) };
                tb.LostKeyboardFocus += (_, _) =>
                {
                    if (NodeCompClip()?.Comp?.Nodes.FirstOrDefault(x => x.Id == selId) is not { } node) return;
                    node.Color = tb.Text.Trim();
                    ed.Touch();
                    RefreshNodeCompUi(); Pv.Sync(ed.Time, false);
                };
                nodeInspector.Children.Add(tb);
            }
            else
                nodeInspector.Children.Add(new TextBlock { Text = "Drag an output port onto an input port to wire nodes.", Opacity = 0.75, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        }

        bool ok = NodeComp.Resolve(g) != null;
        if (nodeStatus != null)
            nodeStatus.Text = ok
                ? (g.Enabled ? "Graph OK — applied while Enable is on (Effect Controls)." : "Graph OK — enable it in Effect Controls to apply.")
                : "Incomplete graph — connect MediaIn through tools into MediaOut (Merge needs fg and bg).";
    }

    Ellipse PortDot(CompNode n, string port, bool output)
    {
        var dot = new Ellipse
        {
            Width = 12, Height = 12, Tag = (n.Id, port, output), Cursor = Cursors.Hand,
        };
        dot.SetResourceReference(Shape.FillProperty, output ? "B.Accent" : "B.Fg.Dim");
        dot.PreviewMouseLeftButtonDown += (s, e) =>
        {
            if (output)
            {
                wireFromId = n.Id + "\n" + port;
                ((UIElement)s!).CaptureMouse();
                e.Handled = true;
                return;
            }
            if (wireFromId == null) return;
            var parts = wireFromId.Split('\n');
            if (parts.Length != 2) return;
            if (NodeCompClip() is not { } c || c.Comp == null) return;
            ed.Edit(() => NodeComp.Connect(c.Comp, parts[0], parts[1], n.Id, port), "Connect nodes");
            wireFromId = null;
            RefreshNodeCompUi(); Pv.Sync(ed.Time, false); BuildInspector();
            e.Handled = true;
        };
        dot.PreviewMouseLeftButtonUp += (s, e) =>
        {
            if (!output || wireFromId == null) return;
            var hit = nodeCanvas != null ? InputHitTestPort(e.GetPosition(nodeCanvas)) : null;
            if (hit is { } t)
            {
                var parts = wireFromId.Split('\n');
                if (parts.Length == 2 && NodeCompClip() is { } c && c.Comp != null)
                {
                    ed.Edit(() => NodeComp.Connect(c.Comp, parts[0], parts[1], t.id, t.port), "Connect nodes");
                    RefreshNodeCompUi(); Pv.Sync(ed.Time, false); BuildInspector();
                }
            }
            wireFromId = null;
            if (Mouse.Captured != null) Mouse.Captured.ReleaseMouseCapture();
            e.Handled = true;
        };
        return dot;
    }

    (string id, string port)? InputHitTestPort(Point p)
    {
        if (nodeCanvas == null) return null;
        foreach (var el in nodeCanvas.Children.OfType<Border>())
        {
            if (el.Child is not StackPanel sp) continue;
            var ports = sp.Children.OfType<Canvas>().LastOrDefault();
            if (ports == null) continue;
            foreach (var dot in ports.Children.OfType<Ellipse>())
            {
                if (dot.Tag is not ValueTuple<string, string, bool> t || t.Item3) continue;
                var tl = dot.TranslatePoint(new Point(0, 0), nodeCanvas);
                var r = new Rect(tl.X - 4, tl.Y - 4, 20, 20);
                if (r.Contains(p)) return (t.Item1, t.Item2);
            }
        }
        return null;
    }

    static (double x, double y) PortPos(CompNode n, string port, bool output)
    {
        double x = n.X + (output ? 126 : port == "bg" ? 76 : 14);
        double y = n.Y + 48;
        return (x, y);
    }
    static Geometry WireGeom(double x1, double y1, double x2, double y2)
    {
        double cx = (x1 + x2) / 2;
        var fig = new PathFigure { StartPoint = new Point(x1, y1), IsClosed = false };
        fig.Segments.Add(new BezierSegment(new Point(cx, y1), new Point(cx, y2), new Point(x2, y2), true));
        return new PathGeometry(new[] { fig });
    }

    void NodeCanvas_Down(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == nodeCanvas) { nodeCompSelected = null; wireFromId = null; RefreshNodeCompUi(); }
    }
    void NodeCanvas_Move(object sender, MouseEventArgs e)
    {
        if (nodeDragId == null || nodeCanvas == null || NodeCompClip()?.Comp is not { } g) return;
        var n = g.Nodes.FirstOrDefault(x => x.Id == nodeDragId); if (n == null) return;
        var p = e.GetPosition(nodeCanvas);
        n.X = Math.Max(0, nodeDragStartX + (p.X - nodeDragOrigin.X));
        n.Y = Math.Max(0, nodeDragStartY + (p.Y - nodeDragOrigin.Y));
        // cheap live move: reposition borders with matching Tag
        foreach (var child in nodeCanvas.Children.OfType<Border>())
            if (child.Tag as string == n.Id) { Canvas.SetLeft(child, n.X); Canvas.SetTop(child, n.Y); }
    }
    void NodeCanvas_Up(object sender, MouseButtonEventArgs e)
    {
        if (nodeDragId != null)
        {
            nodeDragId = null;
            if (Mouse.Captured != null) Mouse.Captured.ReleaseMouseCapture();
            // one undo-friendly commit of positions
            if (NodeCompClip() is { } c)
                ed.Touch(); // mark dirty without duplicating graph if Touch exists
            RefreshNodeCompUi();
        }
        wireFromId = null;
    }
}
