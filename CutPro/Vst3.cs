using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;

namespace CutPro;

/// <summary>
/// VST3 plug-in browser: scans the usual Windows VST3 folders and lists bundles.
/// Full in-process hosting needs a native bridge (no NuGet added here); discovered paths are remembered for when the bridge ships,
/// and the dialog can attach a labelled placeholder effect so the chain documents the intended plug-in.
/// </summary>
public static class Vst3
{
    public sealed record Plugin(string Name, string Path, string Vendor);

    public static IReadOnlyList<Plugin> Scan()
    {
        var roots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), "VST3"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Common Files", "VST3"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Common", "VST3"),
        };
        var list = new List<Plugin>();
        foreach (var root in roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(root, "*.vst3", SearchOption.AllDirectories))
                {
                    string name = Path.GetFileNameWithoutExtension(dir);
                    string vendor = Directory.GetParent(dir)?.Name ?? "";
                    if (vendor.Equals("VST3", StringComparison.OrdinalIgnoreCase)) vendor = "";
                    list.Add(new Plugin(name, dir, vendor));
                }
            }
            catch { /* locked / permission */ }
        }
        return list.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static void Show(Window owner)
    {
        var plugs = Scan();
        var w = new Window
        {
            Title = "VST3 Plug-ins", Width = 560, Height = 480, MinWidth = 420, MinHeight = 320,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.CanResizeWithGrip,
            Owner = owner.IsLoaded ? owner : null,
            WindowStartupLocation = owner.IsLoaded ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        w.SetResourceReference(Window.BackgroundProperty, "B.Popup.Bg");
        w.SetResourceReference(Window.ForegroundProperty, "B.Fg");
        WindowChrome.SetWindowChrome(w, new WindowChrome
        {
            CaptionHeight = 36, GlassFrameThickness = new Thickness(-1),
            ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false,
        });

        var root = new DockPanel(); w.Content = root;
        var title = new DockPanel { Height = 36 };
        DockPanel.SetDock(title, Dock.Top);
        title.SetResourceReference(Panel.BackgroundProperty, "B.Surf.Title");
        var close = new Button { Content = "\uE8BB", Width = 40, Style = owner.TryFindResource("Icon") as Style };
        close.Click += (_, _) => w.Close();
        DockPanel.SetDock(close, Dock.Right);
        title.Children.Add(close);
        title.Children.Add(new TextBlock { Text = "VST3 Plug-ins", FontWeight = FontWeights.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
        root.Children.Add(title);

        var note = new TextBlock
        {
            Text = plugs.Count == 0
                ? "No .vst3 bundles found under Common Files\\VST3. Install plug-ins there, then refresh."
                : $"Found {plugs.Count} plug-in{(plugs.Count == 1 ? "" : "s")}. Hosting runs through a native bridge in a later build — attach a placeholder to remember the plug-in on a clip.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 10, 12, 8), Opacity = 0.9,
        };
        DockPanel.SetDock(note, Dock.Top);
        root.Children.Add(note);

        var list = new ListBox { Margin = new Thickness(12, 0, 12, 8) };
        foreach (var p in plugs)
            list.Items.Add(new ListBoxItem { Content = string.IsNullOrEmpty(p.Vendor) ? p.Name : $"{p.Name}  —  {p.Vendor}", Tag = p, ToolTip = p.Path });
        root.Children.Add(list);

        var foot = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(foot, Dock.Bottom);
        var refresh = new Button { Content = "Refresh", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
        refresh.Click += (_, _) => { w.Close(); Show(owner); };
        var attach = new Button { Content = "Attach placeholder to selection", Padding = new Thickness(12, 6, 12, 6), FontWeight = FontWeights.SemiBold };
        attach.SetResourceReference(Button.BackgroundProperty, "B.Accent");
        attach.SetResourceReference(Button.ForegroundProperty, "B.Accent.Fg");
        attach.Click += (_, _) =>
        {
            if (list.SelectedItem is not ListBoxItem { Tag: Plugin p }) { Alert.Show(w, "Select a plug-in first.", "VST3"); return; }
            if (owner is not MainWindow mw) return;
            mw.AttachVstPlaceholder(p);
            w.Close();
        };
        DockPanel.SetDock(attach, Dock.Right);
        foot.Children.Add(attach);
        foot.Children.Add(refresh);
        root.Children.Add(foot);

        w.ShowDialog();
    }
}

public partial class MainWindow
{
    /// <summary>Documents a chosen VST3 on selected audio clips (passthrough until a native host is wired).</summary>
    public void AttachVstPlaceholder(Vst3.Plugin p)
    {
        var clips = ed.Clips.Where(c => ed.IsSel(c) && Mixer.HasSound(c)).ToList();
        if (clips.Count == 0) { SetTask("Select an audio clip (or linked sound) first", 3500); return; }
        AppSettings.Current.VstPlaceholders ??= new();
        foreach (var c in clips) AppSettings.Current.VstPlaceholders[c.Id] = p.Path;
        AppSettings.Save();
        SetTask($"VST3 “{p.Name}” noted on {clips.Count} clip{(clips.Count == 1 ? "" : "s")} (passthrough until host bridge)", 5000);
    }
}
