using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace CutPro;

/// <summary>The Effects side view rebuilt as a marketplace-style Library: search, categories, hover video-style previews,
/// drag a transition onto a cut (sound included), double-click to apply.</summary>
public partial class MainWindow
{
    void LibraryFilter_Changed(object s, RoutedEventArgs e) => BuildEffectsList();

    void FillLibraryCats()
    {
        if (LibraryCat.Items.Count > 0) return;
        foreach (var c in Library.Categories) LibraryCat.Items.Add(c);
        LibraryCat.SelectedIndex = 0;
        LibraryCat.SelectionChanged += (_, _) => BuildEffectsList();
    }

    void ApplyLibrary(LibItem item)
    {
        switch (item.Kind)
        {
            case LibKind.Transition:
            {
                bool audio = Transitions.Get(item.TransKind!).Fx == Transitions.Fx.Audio;
                int n = ed.ApplyTransition(item.TransKind, item.Dur, null, !audio, audio);
                if (n > 0 && (item.Sfx != SfxKind.None || item.SfxB != SfxKind.None))
                {
                    var plan = Transitions.Compute(ed);
                    foreach (var w in plan.Wins.Where(x => x.D.Name == item.TransKind).OrderBy(x => Math.Abs(x.Cut - ed.Time)).Take(n))
                        Library.PlaceSfxStack(ed, item, w.T0, w.Dur);
                }
                string sound = item.Sfx == SfxKind.None && item.SfxB == SfxKind.None ? ""
                    : item.SfxB != SfxKind.None ? " (layered sound on the timeline)" : " (sound on the timeline)";
                SetTask(n > 0 ? $"“{item.Name}” on {n} cut{(n == 1 ? "" : "s")}" + sound
                              : "No cut near the playhead: park it within 2 s of a cut, or drag onto a cut", 5000);
                break;
            }
            case LibKind.Sound:
                Library.PlaceSfx(ed, item.Sfx, ed.Time, item.Dur);
                SetTask($"“{item.Name}” at the playhead", 3000);
                break;
            case LibKind.Graphic:
                if (GraphicLibrary.All.FirstOrDefault(g => g.Name == item.Graphic) is { } g) AddGraphic(g);
                break;
            case LibKind.Look:
                var clips = ed.Clips.Where(c => ed.IsSel(c) && c.Kind is ClipKind.Video or ClipKind.Image).ToList();
                if (clips.Count == 0) { SetTask("Select a video or picture clip for this look", 3000); return; }
                ed.Edit(() => { foreach (var c in clips) c.Looks = item.Look!.Clone(); }, "Look");
                SetTask($"“{item.Name}” on {clips.Count} clip{(clips.Count == 1 ? "" : "s")}", 3000);
                break;
        }
    }

    /// <summary>Library marketplace: category shelves with large preview cards; hover plays a looping effect preview.</summary>
    void BuildEffectsList()
    {
        FillLibraryCats();
        EffectsList.Children.Clear();
        string q = LibrarySearch.Text ?? "";
        string cat = LibraryCat.SelectedItem as string ?? "All";
        var items = Library.All.Where(i => (cat == "All" || i.Category == cat) && i.Matches(q)).ToList();
        var note = new TextBlock
        {
            Text = Loc.T("Marketplace — hover a card to preview. Drag a transition onto a cut (it brings its sound). Double-click applies at the playhead."),
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(4, 0, 4, 8)
        };
        note.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        EffectsList.Children.Add(note);
        string? last = null;
        WrapPanel? wrap = null;
        foreach (var item in items)
        {
            if (item.Category != last)
            {
                last = item.Category;
                EffectsList.Children.Add(new TextBlock { Text = last, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 12, 0, 6), FontSize = 13 });
                wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
                EffectsList.Children.Add(wrap);
            }
            wrap!.Children.Add(LibraryCard(item));
        }
        if (items.Count == 0)
            EffectsList.Children.Add(new TextBlock { Text = Loc.T("Nothing matches."), Margin = new Thickness(8, 8, 8, 8) });
        if (cat is "All" or "Classic")
        {
            BuildTransPresetList();
            BuildPresetList();
        }
    }

    FrameworkElement LibraryCard(LibItem item)
    {
        var card = new Border
        {
            Width = 168, Margin = new Thickness(4), Cursor = Cursors.Hand, CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1), ClipToBounds = true, ToolTip = item.Help,
        };
        card.SetResourceReference(Border.BorderBrushProperty, "B.Border");
        card.SetResourceReference(Border.BackgroundProperty, "B.Input.Bg");

        var stack = new StackPanel();
        var previewHost = new Border { Height = 94, CornerRadius = new CornerRadius(7, 7, 0, 0), ClipToBounds = true };
        previewHost.SetResourceReference(Border.BackgroundProperty, "B.Strip");
        var preview = new Image
        {
            Source = LibPreview.Still(item), Stretch = Stretch.UniformToFill,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
        };
        previewHost.Child = preview;
        stack.Children.Add(previewHost);

        var meta = new StackPanel { Margin = new Thickness(8, 6, 8, 8) };
        meta.Children.Add(new TextBlock
        {
            Text = item.Name, FontWeight = FontWeights.SemiBold, FontSize = 12,
            TextWrapping = TextWrapping.Wrap, MaxHeight = 36, TextTrimming = TextTrimming.CharacterEllipsis,
        });
        string badge = item.Kind switch
        {
            LibKind.Transition => item.SfxB != SfxKind.None ? Loc.T("layered sound") : item.Sfx != SfxKind.None ? Loc.T("with sound") : "Transition",
            LibKind.Sound => $"{item.Dur:0.##} s",
            LibKind.Look => "Look",
            LibKind.Graphic => "Graphic",
            _ => item.Kind.ToString(),
        };
        var sub = new TextBlock { Text = badge, FontSize = 10, Opacity = 0.72 };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "B.Fg.Dim");
        meta.Children.Add(sub);
        stack.Children.Add(meta);
        card.Child = stack;

        bool hovering = false;
        card.MouseEnter += (_, _) =>
        {
            hovering = true;
            card.SetResourceReference(Border.BorderBrushProperty, "B.Accent");
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.35 };
            LibPreview.Animate(preview, item, () => hovering && card.IsMouseOver);
            ShowMarketPopup(card, item, preview);
        };
        card.MouseLeave += (_, _) =>
        {
            hovering = false;
            card.SetResourceReference(Border.BorderBrushProperty, "B.Border");
            card.Effect = null;
            preview.Source = LibPreview.Still(item);
            HideMarketPopup();
        };

        if (item.Kind is LibKind.Transition or LibKind.Sound)
        {
            card.MouseRightButtonUp += (_, e) =>
            {
                var menu = new ContextMenu();
                menu.Items.Add(new MenuItem { Header = "Swap sound effect", IsEnabled = false });
                foreach (var k in Sfx.Swappable)
                {
                    var mi = new MenuItem { Header = Sfx.Label(k), IsChecked = item.Sfx == k };
                    var kind = k;
                    mi.Click += (_, _) => { item.Sfx = kind; BuildEffectsList(); SetTask($"“{item.Name}” sound → {Sfx.Label(kind)}", 2500); };
                    menu.Items.Add(mi);
                }
                if (item.Kind == LibKind.Transition)
                {
                    menu.Items.Add(new Separator());
                    menu.Items.Add(new MenuItem { Header = "Swap 2nd layer sound", IsEnabled = false });
                    foreach (var k in Sfx.Swappable)
                    {
                        var mi = new MenuItem { Header = Sfx.Label(k), IsChecked = item.SfxB == k };
                        var kind = k;
                        mi.Click += (_, _) => { item.SfxB = kind; BuildEffectsList(); SetTask($"“{item.Name}” 2nd sound → {Sfx.Label(kind)}", 2500); };
                        menu.Items.Add(mi);
                    }
                }
                menu.PlacementTarget = card;
                menu.IsOpen = true;
                e.Handled = true;
            };
        }

        Point? down = null;
        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) { ApplyLibrary(item); e.Handled = true; return; }
            down = e.GetPosition(card);
        };
        card.PreviewMouseMove += (_, e) =>
        {
            if (down is not { } p0 || e.LeftButton != MouseButtonState.Pressed) { down = null; return; }
            if ((e.GetPosition(card) - p0).Length < 4) return;
            down = null;
            HideMarketPopup();
            var data = new DataObject();
            data.SetData("CutPro.Library", item.Id);
            if (item.Kind == LibKind.Transition && item.TransKind != null) data.SetData("CutPro.Transition", item.TransKind);
            if (item.Kind == LibKind.Preset && item.Preset != null) data.SetData("CutPro.Preset", item.Preset);
            DragDrop.DoDragDrop(card, data, DragDropEffects.Copy);
        };
        return card;
    }

    Popup? marketPopup;
    Image? marketPopupImg;
    LibItem? marketPopupItem;
    bool marketPopupLive;

    void ShowMarketPopup(FrameworkElement anchor, LibItem item, Image sourcePreview)
    {
        HideMarketPopup();
        marketPopupItem = item;
        marketPopupLive = true;
        marketPopupImg = new Image { Width = 280, Height = 158, Stretch = Stretch.UniformToFill, Source = sourcePreview.Source };
        var frame = new Border
        {
            Child = marketPopupImg, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1),
            Padding = new Thickness(0), ClipToBounds = true,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Opacity = 0.45 },
        };
        frame.SetResourceReference(Border.BorderBrushProperty, "B.Accent");
        frame.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        var label = new TextBlock
        {
            Text = item.Name + (string.IsNullOrEmpty(item.Help) ? "" : " — " + item.Help),
            Margin = new Thickness(10, 6, 10, 8), FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 280, Opacity = 0.9,
        };
        var stack = new StackPanel();
        stack.Children.Add(frame);
        stack.Children.Add(label);
        marketPopup = new Popup
        {
            Child = new Border { Child = stack, Padding = new Thickness(4), Background = Brushes.Transparent },
            PlacementTarget = anchor, Placement = PlacementMode.Right, HorizontalOffset = 10, StaysOpen = true,
            AllowsTransparency = true, IsOpen = true,
        };
        // keep large popup preview synced with the card animation
        EventHandler? tick = null;
        tick = (_, _) =>
        {
            if (!marketPopupLive || marketPopup is not { IsOpen: true } || marketPopupImg == null || marketPopupItem == null)
            {
                CompositionTarget.Rendering -= tick;
                return;
            }
            marketPopupImg.Source = sourcePreview.Source;
        };
        CompositionTarget.Rendering += tick;
    }

    void HideMarketPopup()
    {
        marketPopupLive = false;
        if (marketPopup != null) { marketPopup.IsOpen = false; marketPopup = null; }
        marketPopupImg = null;
        marketPopupItem = null;
    }
}
