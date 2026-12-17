using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;

namespace CutPro;

/// <summary>
/// VST3 plug-in browser: scans the usual Windows VST3 folders, optionally probes factory metadata,
/// and attaches a real in-process insert (<see cref="Vst3Host"/>) on selected audio clips / the track.
/// </summary>
public static class Vst3
{
    public sealed record Plugin(string Name, string Path, string Vendor, string? CidHex = null, string SubCategories = "");

    public static IReadOnlyList<Plugin> Scan(bool probeFactory = false)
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
                    if (probeFactory)
                    {
                        var classes = Vst3Host.Probe(dir);
                        if (classes.Count > 0)
                        {
                            foreach (var c in classes.Where(c => !c.IsInstrument))
                                list.Add(new Plugin(c.Name, dir, string.IsNullOrEmpty(c.Vendor) ? vendor : c.Vendor, Vst3Host.CidHex(c.Cid), c.SubCategories));
                            continue;
                        }
                    }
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
                : $"Found {plugs.Count} plug-in{(plugs.Count == 1 ? "" : "s")}. Attach runs the plug-in in-process on selected audio (stereo, 48 kHz; default settings; no editor UI yet).",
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
        var probe = new Button { Content = "Rescan with factory info", Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0),
                                 ToolTip = "Loads each module once to read class names (slower; skips instruments)" };
        probe.Click += (_, _) =>
        {
            list.Items.Clear();
            var deep = Scan(probeFactory: true);
            note.Text = deep.Count == 0
                ? "No loadable Audio Module Class plug-ins found."
                : $"Found {deep.Count} effect class{(deep.Count == 1 ? "" : "es")} (factory probe).";
            foreach (var p in deep)
                list.Items.Add(new ListBoxItem { Content = string.IsNullOrEmpty(p.Vendor) ? p.Name : $"{p.Name}  —  {p.Vendor}", Tag = p, ToolTip = p.Path });
        };
        var attach = new Button { Content = "Attach to selection", Padding = new Thickness(12, 6, 12, 6), FontWeight = FontWeights.SemiBold };
        attach.SetResourceReference(Button.BackgroundProperty, "B.Accent");
        attach.SetResourceReference(Button.ForegroundProperty, "B.Accent.Fg");
        attach.Click += (_, _) =>
        {
            if (list.SelectedItem is not ListBoxItem { Tag: Plugin p }) { Alert.Show(w, "Select a plug-in first.", "VST3"); return; }
            if (owner is not MainWindow mw) return;
            mw.AttachVst(p);
            w.Close();
        };
        DockPanel.SetDock(attach, Dock.Right);
        foot.Children.Add(attach);
        foot.Children.Add(refresh);
        foot.Children.Add(probe);
        root.Children.Add(foot);

        w.ShowDialog();
    }
}

public partial class MainWindow
{
    /// <summary>Adds a VST3 insert on selected audio clips (live mixer + export). Falls back to a note if the module will not load.</summary>
    public void AttachVst(Vst3.Plugin p)
    {
        var clips = ed.Clips.Where(c => ed.IsSel(c) && Mixer.HasSound(c)).ToList();
        if (clips.Count == 0) { SetTask("Select an audio clip (or linked sound) first", 3500); return; }

        // validate load once on the UI thread before writing the project
        string? cid = p.CidHex;
        if (cid == null)
        {
            var classes = Vst3Host.Probe(p.Path).Where(c => !c.IsInstrument).ToList();
            if (classes.Count > 0) { cid = Vst3Host.CidHex(classes[0].Cid); p = p with { Name = classes[0].Name, CidHex = cid, Vendor = classes[0].Vendor }; }
        }
        using (var trial = Vst3Host.Open(p.Path, cid))
        {
            if (trial == null)
            {
                Alert.Show(this, $"Could not load “{p.Name}” as a stereo insert.\n\nOnly effect plug-ins with a stereo audio I/O are supported in this build (no instruments / editor UI yet).", "VST3");
                return;
            }
            if (string.IsNullOrEmpty(cid)) cid = trial.CidHex;
            if (!string.IsNullOrEmpty(trial.Name)) p = p with { Name = trial.Name };
        }

        var fx = AudioDsp.NewVst3(p.Path, p.Name, cid);
        ed.Edit(() =>
        {
            foreach (var c in clips)
            {
                var list = c.AudioFx?.Select(e => e.Clone()).ToList() ?? new List<AudioEffect>();
                list.Add(fx.Clone());
                c.AudioFx = list;
            }
        }, "Attach VST3");
        // keep a path note for older builds / diagnostics
        AppSettings.Current.VstPlaceholders ??= new();
        foreach (var c in clips) AppSettings.Current.VstPlaceholders[c.Id] = p.Path;
        AppSettings.Save();
        SetTask($"VST3 “{p.Name}” on {clips.Count} clip{(clips.Count == 1 ? "" : "s")}", 4000);
        BuildInspector();
    }

    /// <summary>Legacy name kept for any callers; same as <see cref="AttachVst"/>.</summary>
    public void AttachVstPlaceholder(Vst3.Plugin p) => AttachVst(p);
}
