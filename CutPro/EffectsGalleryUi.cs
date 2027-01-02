using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace CutPro;

/// <summary>Direction B · Card Gallery: large preview cards, pack store, inspector, search, favorites, recents.</summary>
public partial class MainWindow
{
    Border? effectsGallery;
    EffectsCat galleryCat = EffectsCat.Trans;
    string gallerySub = "All";
    string galleryQuery = "";
    string? galleryPackId;
    EffectsItem? galleryFocus;
    EffectsItem? galleryApplied;
    bool galleryInspector;
    bool galleryStates;
    bool galleryMuted;
    bool galleryLoading;
    readonly List<string> galleryRecents = new();
    HashSet<string>? galleryFavs;
    TextBox? gallerySearch;
    TextBlock? galleryPreviewLabel;
    Border? galleryToast;
    readonly Dictionary<string, Border> galleryCards = new();
    readonly Dictionary<string, ImageSource> galleryPosters = new(StringComparer.Ordinal);
    readonly HashSet<string> galleryPosterBusy = new(StringComparer.Ordinal);
    Image? galleryViewerImage;
    int galleryPosterGen;

    internal bool EffectsGalleryOpen => effectsGallery is { IsVisible: true };
    internal FrameworkElement? EffectsGalleryForTest => effectsGallery;
    internal EffectsItem? EffectsFocusForTest => galleryFocus;

    internal void InitEffectsGallery()
    {
        EnsureExtraTemplates();
        galleryFavs = new HashSet<string>(S.LibraryFavorites ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        galleryRecents.Clear();
        if (S.LibraryRecents != null) galleryRecents.AddRange(S.LibraryRecents);
    }

    internal void ShowPackForTest(string id) { galleryStates = false; galleryCat = EffectsCat.Packs; galleryPackId = id; RebuildGallery(); }
    internal void SearchEffectsForTest(string q) { galleryQuery = q ?? ""; if (EffectsGalleryOpen) RebuildGallery(); }
    internal void OpenGalleryInspectorForTest() { galleryStates = false; galleryInspector = true; RebuildGallery(); }
    internal void ShowGalleryStatesForTest() { galleryStates = true; galleryInspector = false; galleryQuery = "baptism water"; RebuildGallery(); }
    internal void ClearGalleryAppliedForTest() { galleryApplied = null; galleryToast = null; }

    internal bool GalleryPreviewIsClipForTest()
    {
        if (effectsGallery == null) return false;
        if (FindPreview(effectsGallery) is not Image img || img.Source == null || img.Tag as string != "fx-preview") return false;
        return PreviewHasPicture(img.Source);
    }

    internal bool GalleryHeroBadgeFitsForTest()
    {
        if (effectsGallery == null) return false;
        double widest = 0;
        int n = 0;
        CollectFreeBadges(effectsGallery, ref widest, ref n);
        return n > 0 && widest > 8 && widest < 72;
    }

    static void CollectFreeBadges(DependencyObject root, ref double widest, ref int n)
    {
        if (root is Border b && b.Child is TextBlock tb && tb.Text == "FREE" && b.ActualWidth > 0)
        {
            n++;
            widest = Math.Max(widest, b.ActualWidth);
        }
        int c = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < c; i++)
            CollectFreeBadges(VisualTreeHelper.GetChild(root, i), ref widest, ref n);
    }

    static bool PreviewHasPicture(ImageSource source)
    {
        const int w = 48, h = 28;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
            dc.DrawImage(source, new Rect(0, 0, w, h));
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var px = new byte[w * h * 4];
        rtb.CopyPixels(px, w * 4, 0);
        var colors = new HashSet<int>();
        int fallback = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            int b = px[i], g = px[i + 1], r = px[i + 2];
            colors.Add((r >> 3) << 10 | (g >> 3) << 5 | (b >> 3));
            // The old empty-footage fallback was a flat blue field, not a clip or sample frame.
            if (Math.Abs(r - 55) < 8 && Math.Abs(g - 110) < 8 && Math.Abs(b - 190) < 8) fallback++;
        }
        return colors.Count >= 8 && fallback < w * h / 3;
    }

    static Image? FindPreview(DependencyObject root)
    {
        if (root is Image img && img.Tag as string == "fx-preview") return img;
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
            if (FindPreview(VisualTreeHelper.GetChild(root, i)) is { } found) return found;
        return null;
    }

    internal void ToggleEffectsGallery()
    {
        if (EffectsGalleryOpen) CloseEffectsGallery();
        else OpenEffectsGallery();
    }

    internal void OpenEffectsGallery(EffectsCat cat = EffectsCat.Trans)
    {
        InitEffectsGallery();
        galleryCat = cat == EffectsCat.Packs || cat == EffectsCat.Fav ? cat : cat;
        galleryInspector = false;
        galleryStates = false;
        galleryPackId = null;
        if (LayoutScreen != DesktopScreen.Edit) ShowDesktopScreen(DesktopScreen.Edit, animate: false);
        EnsureEffectsGallery();
        SetSideBar(false, animate: false);
        effectsGallery!.Visibility = Visibility.Visible;
        PlaceGallery();
        RebuildGallery();
        gallerySearch?.Focus();
        AutomationProperties.SetName(effectsGallery, "Effects");
        SetTask("Effects", 1200);
    }

    internal void CloseEffectsGallery()
    {
        if (effectsGallery != null) effectsGallery.Visibility = Visibility.Collapsed;
        galleryInspector = false;
        ApplyEditFidelity();
    }

    void EnsureEffectsGallery()
    {
        if (effectsGallery != null) return;
        effectsGallery = new Border { Visibility = Visibility.Collapsed, Padding = new Thickness(14), HorizontalAlignment = HorizontalAlignment.Left };
        Grid.SetRow(effectsGallery, 2);
        Grid.SetColumnSpan(effectsGallery, 4);
        Panel.SetZIndex(effectsGallery, 28);
        Frame.Children.Add(effectsGallery);
        ThemeManager.Changed += () => { if (EffectsGalleryOpen) RebuildGallery(); };
    }

    void PlaceGallery()
    {
        if (effectsGallery == null) return;
        effectsGallery.HorizontalAlignment = HorizontalAlignment.Stretch;
        effectsGallery.Width = double.NaN;
        effectsGallery.Margin = new Thickness(0, 0, 0, Math.Max(120, TimelineRowHeight() + 36));
    }

    double TimelineRowHeight()
    {
        try { return Math.Max(84, Tl?.ActualHeight ?? 120); }
        catch { return 120; }
    }

    EffectsPalette GalPal()
    {
        bool light = ThemeManager.Current.Name.Contains("Light", StringComparison.OrdinalIgnoreCase)
                     || ThemeManager.Current.P.GetValueOrDefault("Win.Bg") is string bg && bg.StartsWith("#F", StringComparison.OrdinalIgnoreCase);
        return EffectsTokens.Palette(light);
    }

    static SolidColorBrush Gb(string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex.StartsWith('#') ? hex : "#" + hex)!;
        var b = new SolidColorBrush(c); b.Freeze(); return b;
    }

    void RebuildGallery()
    {
        if (effectsGallery == null) return;
        var p = GalPal();
        LibPreview.BindFootage(ed);
        bool spread = galleryCat == EffectsCat.Packs || galleryInspector || galleryStates;
        effectsGallery.Background = galleryInspector ? Brushes.Transparent : Gb(p.Bg);
        PlaceGallery();
        var root = new DockPanel { Background = galleryInspector ? Brushes.Transparent : Gb(p.Bg) };
        if (galleryStates)
            root.Children.Add(BuildStatesGrid(p));
        else if (galleryCat == EffectsCat.Packs && galleryPackId != null)
            root.Children.Add(BuildPackPage(p));
        else if (galleryCat == EffectsCat.Packs)
            root.Children.Add(BuildStore(p));
        else
            root.Children.Add(BuildBrowse(p));
        effectsGallery.Child = root;
    }

    UIElement BuildBrowse(EffectsPalette p)
    {
        var row = new Grid { Background = Brushes.Transparent };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(EffectsTokens.LibraryWidth) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(EffectsTokens.InspectorWidth) });
        var lib = PaneGal(p, BuildLibrary(p, 3, EffectsTokens.CardWidth));
        Grid.SetColumn(lib, 0); row.Children.Add(lib);
        var viewer = PaneGal(p, BuildViewer(p));
        Grid.SetColumn(viewer, 2); row.Children.Add(viewer);
        var insp = PaneGal(p, BuildGalleryInspector(p));
        Grid.SetColumn(insp, 4); row.Children.Add(insp);
        // A Grid keeps the library/inspector row stretched. A DockPanel would shrink the row
        // to its content as soon as the toast is added, which parked the inspector on the left.
        var wrap = new Grid { Background = Brushes.Transparent };
        wrap.Children.Add(row);
        if (galleryToast != null)
        {
            if (galleryToast.Parent is Panel old) old.Children.Remove(galleryToast);
            else if (galleryToast.Parent is Decorator dec) dec.Child = null;
            galleryToast.HorizontalAlignment = HorizontalAlignment.Center;
            galleryToast.VerticalAlignment = VerticalAlignment.Bottom;
            galleryToast.Margin = new Thickness(0, 0, 0, 16);
            wrap.Children.Add(galleryToast);
        }
        return wrap;
    }

    Border PaneGal(EffectsPalette p, UIElement child) => new()
    {
        Background = Gb(p.Surface), BorderBrush = Gb(p.Border), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(EffectsTokens.PanelRadius), Child = child, ClipToBounds = true,
    };

    UIElement BuildLibrary(EffectsPalette p, int cols, double cardW)
    {
        var dock = new DockPanel();
        var rail = BuildRail(p);
        DockPanel.SetDock(rail, Dock.Left);
        dock.Children.Add(rail);
        var body = new DockPanel { Margin = new Thickness(EffectsTokens.PanePad) };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var cat = galleryCat == EffectsCat.Fav ? new EffectsCategory { Label = "Favorites", Short = "Favorites" } : EffectsCatalog.Of(galleryCat);
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new TextBlock { Text = galleryInspector ? cat.Short : cat.Label, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Gb(p.Text), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        int count = VisibleItems().Count();
        title.Children.Add(new TextBlock { Text = count.ToString(), FontSize = 12, Foreground = Gb(p.Text2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(title, Dock.Left);
        head.Children.Add(title);
        gallerySearch = SearchBox(p, "Search " + cat.Short.ToLowerInvariant());
        var searchChrome = gallerySearch.Tag as Border ?? new Border { Child = gallerySearch };
        DockPanel.SetDock(searchChrome, Dock.Right);
        head.Children.Add(searchChrome);
        if (galleryCat == EffectsCat.Sfx)
        {
            var mute = GalBtn(p, galleryMuted ? "Unmute" : "Mute", false, () => { galleryMuted = !galleryMuted; RebuildGallery(); });
            DockPanel.SetDock(mute, Dock.Right);
            mute.Margin = new Thickness(0, 0, 8, 0);
            head.Children.Add(mute);
        }
        DockPanel.SetDock(head, Dock.Top);
        body.Children.Add(head);

        if (!PackStore.Online)
        {
            var off = OfflineBanner(p);
            DockPanel.SetDock(off, Dock.Top);
            body.Children.Add(off);
        }

        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        chips.Children.Add(ChipGal(p, "All", gallerySub == "All", () => { gallerySub = "All"; RebuildGallery(); }));
        if (galleryCat is not EffectsCat.Fav and not EffectsCat.Packs)
            foreach (var s in EffectsGalleryItems.Subs(galleryCat))
                chips.Children.Add(ChipGal(p, s, gallerySub == s, () => { gallerySub = s; RebuildGallery(); }));
        DockPanel.SetDock(chips, Dock.Top);
        body.Children.Add(chips);

        if (galleryRecents.Count > 0 && string.IsNullOrWhiteSpace(galleryQuery))
        {
            var recLab = new TextBlock { Text = "RECENTLY USED", FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = Gb(p.Text2), Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(recLab, Dock.Top);
            body.Children.Add(recLab);
            var rec = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            foreach (var id in galleryRecents.Take(cols > 1 ? 4 : 1))
                if (EffectsGalleryItems.Find(id) is { } it) rec.Children.Add(RecentChip(p, it));
            DockPanel.SetDock(rec, Dock.Top);
            body.Children.Add(rec);
        }

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (galleryLoading)
            scroll.Content = SkeletonGrid(p, cols, cardW);
        else
        {
            var items = VisibleItems().ToList();
            if (items.Count == 0) scroll.Content = EmptyState(p);
            else
            {
                var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = cols };
                galleryCards.Clear();
                foreach (var it in items) grid.Children.Add(BuildCard(p, it, cardW));
                scroll.Content = grid;
            }
        }
        body.Children.Add(scroll);
        dock.Children.Add(body);
        return dock;
    }

    IEnumerable<EffectsItem> VisibleItems()
    {
        var favs = galleryFavs ?? new HashSet<string>();
        foreach (var it in EffectsGalleryItems.All)
        {
            if (galleryCat == EffectsCat.Fav) { if (!favs.Contains(it.Id) && !favs.Contains(it.Name)) continue; }
            else if (it.Cat != galleryCat) continue;
            if (gallerySub != "All" && it.Sub != gallerySub) continue;
            if (!it.Matches(galleryQuery)) continue;
            yield return it;
        }
    }

    UIElement BuildRail(EffectsPalette p)
    {
        var col = new StackPanel { Width = EffectsTokens.RailWidth, Margin = new Thickness(0, 8, 0, 0) };
        void Rail(EffectsCat id, string label)
        {
            bool on = galleryCat == id;
            var btn = new Button
            {
                Background = on ? Gb(p.Gold) : Brushes.Transparent,
                Foreground = Gb(on ? p.OnGold : p.Text2),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(2, 0, 2, 2),
                Padding = new Thickness(0, 6, 0, 6),
                MinHeight = EffectsTokens.MinHit,
                Cursor = Cursors.Hand,
                Content = RailContent(id, label, on, p),
            };
            if (on) btn.Background = new SolidColorBrush(Color.FromArgb(lightAlpha(p), 242, 201, 76));
            if (on) { btn.Background = Gb(p.Surface); btn.BorderBrush = Gb(p.Gold); btn.BorderThickness = new Thickness(1); }
            AutomationProperties.SetName(btn, label);
            var go = id;
            btn.Click += (_, _) => { galleryCat = go; gallerySub = "All"; galleryPackId = null; galleryInspector = false; RebuildGallery(); };
            col.Children.Add(btn);
        }
        foreach (var c in EffectsCatalog.Categories) Rail(c.Id, c.Short);
        Rail(EffectsCat.Packs, "Packs");
        Rail(EffectsCat.Fav, "Favorites");
        var border = new Border { BorderBrush = Gb(p.Border), BorderThickness = new Thickness(0, 0, 1, 0), Child = col };
        return border;
        static byte lightAlpha(EffectsPalette pal) => pal.Bg.StartsWith("#F") ? (byte)40 : (byte)36;
    }

    Border BuildCard(EffectsPalette p, EffectsItem it, double cardW)
    {
        double h = Math.Round(cardW * 9 / 16);
        bool installed = PackStore.Installed(it.PackId);
        bool used = galleryApplied?.Id == it.Id;
        var art = CardArt(it, cardW, h);
        var overlay = new Grid();
        overlay.Children.Add(art);
        var badges = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
        badges.Children.Add(Badge(p, "FREE", p.Success));
        if (it.HasSound) badges.Children.Add(Badge(p, "SND", p.Text));
        if (it.Dur > 0) badges.Children.Add(Badge(p, it.Dur.ToString("0.0") + "s", p.Text));
        if (!installed) badges.Children.Add(Badge(p, "GET", p.Text));
        overlay.Children.Add(badges);
        if (galleryFavs?.Contains(it.Id) == true)
            overlay.Children.Add(new TextBlock { Text = "★", Foreground = Gb(EffectsTokens.VGold), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 7, 6) });

        var card = new Border
        {
            Width = cardW, Margin = new Thickness(0, 0, EffectsTokens.CardGap, EffectsTokens.CardRowGap),
            CornerRadius = new CornerRadius(EffectsTokens.CardRadius),
            BorderBrush = galleryFocus?.Id == it.Id ? Gb(p.Ring) : Brushes.Transparent,
            BorderThickness = new Thickness(galleryFocus?.Id == it.Id ? 2 : 0),
            Cursor = Cursors.Hand, Background = Brushes.Transparent,
            Child = new StackPanel
            {
                Children =
                {
                    new Border { CornerRadius = new CornerRadius(EffectsTokens.CardRadius), ClipToBounds = true, Child = overlay, Height = h },
                    NameRow(p, it, used),
                    new TextBlock { Text = it.Sub, FontSize = 11, Foreground = Gb(p.Text2), Margin = new Thickness(0, 1, 0, 0) },
                }
            },
        };
        AutomationProperties.SetName(card, it.AccessibleName(installed));
        card.MouseEnter += (_, _) => HoverCard(card, it, true);
        card.MouseLeave += (_, _) => HoverCard(card, it, false);
        card.MouseMove += (_, e) => ScrubCard(it, e.GetPosition(card).X / Math.Max(1, card.ActualWidth));
        card.MouseLeftButtonDown += (_, e) =>
        {
            galleryFocus = it;
            if (e.ClickCount == 2) { ApplyGalleryItem(it); e.Handled = true; }
        };
        card.MouseMove += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed && galleryFocus?.Id == it.Id)
            {
                var data = new DataObject("CutPro.Effects", it.Id);
                DragDrop.DoDragDrop(card, data, DragDropEffects.Copy);
            }
        };
        galleryCards[it.Id] = card;
        return card;
    }

    UIElement NameRow(EffectsPalette p, EffectsItem it, bool used)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 0) };
        if (used) row.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = Gb(p.Success), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = it.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Gb(p.Text), TextTrimming = TextTrimming.CharacterEllipsis });
        return row;
    }

    UIElement CardArt(EffectsItem it, double w, double h)
    {
        if (it.Cat == EffectsCat.Sfx) return WaveArt(w, h);
        LibPreview.BindFootage(ed);
        var img = new Image { Width = w, Height = h, Stretch = Stretch.UniformToFill, Tag = "fx-preview" };
        img.Source = PreviewSource(it, w, h, 0.45);
        return img;
    }

    ImageSource PreviewSource(EffectsItem it, double w, double h, double q)
    {
        if (galleryPosters.TryGetValue(PosterKey(it.Id, w, h, q), out var cached)) return cached;
        if (EffectLibrary.Find(it.Id) is { } def && PreviewClipPath() is { } clip)
        {
            // The first card renders now so the self-test sees a real frame. The rest fill in behind it.
            if (galleryPosters.Count == 0)
            {
                var sync = RenderPoster(def, clip, q, w, h);
                if (sync != null)
                {
                    galleryPosters[PosterKey(it.Id, w, h, q)] = sync;
                    return sync;
                }
            }
            QueuePoster(def, clip, q, w, h);
        }
        if (GalleryClipPath() == null) return PlaceholderImage(w, h);
        if (it.Engine == EffectsEngine.Overlay) return OverlayPreview(it, w, h);
        if (it.Engine == EffectsEngine.ColorLook) return ColorLookPreview(it, w, h);
        var lib = LibOf(it);
        if (lib != null) return LibPreview.Frame(lib, q, w, h, badge: false);
        return ClipStill(w, h);
    }

    static string PosterKey(string id, double w, double h, double q) => id + "|" + (int)w + "x" + (int)h + "|" + q.ToString("0.00");

    string? GalleryClipPath()
    {
        LibPreview.BindFootage(ed);
        var clip = ed.Clips.FirstOrDefault(c => c.Kind is ClipKind.Video or ClipKind.Image && ed.MediaOf(c) is { } m && File.Exists(m.Path));
        if (clip != null && ed.MediaOf(clip) is { } media) return media.Path;
        return null;
    }

    string? PreviewClipPath() => GalleryClipPath() ?? EffectPlaceholder.ClipPath();

    ImageSource PlaceholderImage(double w, double h)
    {
        int pw = Math.Max(8, (int)Math.Round(w)) & ~1;
        int ph = Math.Max(8, (int)Math.Round(h)) & ~1;
        var bgra = EffectPlaceholder.StillBgra(pw, ph);
        var bmp = BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Bgra32, null, bgra, pw * 4);
        bmp.Freeze();
        return bmp;
    }

    string PreviewLabel(string name) => GalleryClipPath() == null ? EffectPlaceholder.Hint : "Preview: " + name;

    static ImageSource? RenderPoster(EffectDef def, string clip, double q, double w, double h)
    {
        int pw = Math.Max(8, (int)Math.Round(w)) & ~1;
        int ph = Math.Max(8, (int)Math.Round(h)) & ~1;
        var bgra = EffectPreview.Bgra(def, clip, EffectPreview.PreviewTime(def, q), pw, ph);
        if (bgra == null) return null;
        var bmp = BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Bgra32, null, bgra, pw * 4);
        bmp.Freeze();
        return bmp;
    }

    void QueuePoster(EffectDef def, string clip, double q, double w, double h)
    {
        string key = PosterKey(def.Id, w, h, q);
        if (!galleryPosterBusy.Add(key)) return;
        int gen = galleryPosterGen;
        Task.Run(() =>
        {
            var img = RenderPoster(def, clip, q, w, h);
            Dispatcher.BeginInvoke(() =>
            {
                galleryPosterBusy.Remove(key);
                if (img == null || gen != galleryPosterGen) return;
                galleryPosters[key] = img;
                if (galleryCards.TryGetValue(def.Id, out var card) && FindPreview(card) is Image preview)
                    preview.Source = img;
                if (galleryFocus?.Id == def.Id && galleryViewerImage != null)
                    galleryViewerImage.Source = img;
            });
        });
    }

    static LibItem? LibOf(EffectsItem it) => it.Engine switch
    {
        EffectsEngine.Transition => Library.All.FirstOrDefault(x => x.Kind == LibKind.Transition && (x.Name == it.Name || x.TransKind == it.EngineId))
            ?? new LibItem { Name = it.Name, Kind = LibKind.Transition, TransKind = it.EngineId, Dur = it.Dur },
        EffectsEngine.Graphic => Library.All.FirstOrDefault(x => x.Kind == LibKind.Graphic && (x.Graphic == it.EngineId || x.Name == it.Name))
            ?? new LibItem { Name = it.Name, Kind = LibKind.Graphic, Graphic = it.EngineId },
        EffectsEngine.Look => Library.All.FirstOrDefault(x => x.Kind == LibKind.Look && (x.Name == it.EngineId || x.Name == it.Name)),
        EffectsEngine.Sound => Library.All.FirstOrDefault(x => x.Kind == LibKind.Sound && x.Name.StartsWith(it.Name, StringComparison.OrdinalIgnoreCase)),
        _ => null,
    };

    ImageSource ClipStill(double w, double h) => LibPreview.FootageStill(w, h);

    ImageSource ColorLookPreview(EffectsItem it, double w, double h)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            var frame = new Rect(0, 0, w, h);
            dc.DrawImage(ClipStill(w, h), frame);
            Color wash = it.EngineId switch
            {
                "Black & White" => Color.FromArgb(150, 40, 40, 40),
                "Teal & Orange" => Color.FromArgb(70, 20, 90, 110),
                "Golden Hour" => Color.FromArgb(70, 220, 140, 40),
                "Warm Film" => Color.FromArgb(60, 180, 90, 40),
                _ => Color.FromArgb(55, 30, 30, 40),
            };
            dc.DrawRectangle(new SolidColorBrush(wash), null, frame);
        }
        g.Freeze();
        var img = new DrawingImage(g); img.Freeze();
        return img;
    }

    ImageSource OverlayPreview(EffectsItem it, double w, double h)
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            var frame = new Rect(0, 0, w, h);
            dc.DrawImage(ClipStill(w, h), frame);
            dc.DrawImage(OverlayGen.Poster(it, Math.Max(8, (int)w), Math.Max(8, (int)h)), frame);
        }
        g.Freeze();
        var img = new DrawingImage(g); img.Freeze();
        return img;
    }

    static UIElement WaveArt(double w, double h)
    {
        var g = new Grid { Width = w, Height = h, Background = new LinearGradientBrush(Color.FromRgb(0x1E, 0x1A, 0x12), Color.FromRgb(0x0B, 0x09, 0x06), 160) };
        var wave = new Polyline { Stroke = new SolidColorBrush(Color.FromRgb(0xFF, 0xD2, 0x5A)), StrokeThickness = 1.2, Margin = new Thickness(8, 18, 8, 18) };
        for (int i = 0; i < 32; i++)
        {
            double x = 8 + i * (w - 16) / 31;
            double a = 8 + 10 * Math.Abs(Math.Sin(i * 0.61) * Math.Cos(i * 0.19));
            wave.Points.Add(new Point(x, h / 2 - a));
        }
        g.Children.Add(wave);
        return g;
    }

    UIElement PackHeroArt(PackManifest pack, double w, double h)
    {
        var g = new Grid { ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        var heroItem = EffectsGalleryItems.InPack(pack.Id).FirstOrDefault();
        g.Children.Add(new Image { Source = heroItem == null ? ClipStill(w, h) : PreviewSource(heroItem, w, h, 0.45), Stretch = Stretch.UniformToFill });
        g.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(40, 0, 0, 0), Color.FromArgb(210, 0, 0, 0), 90) });
        _ = pack;
        return g;
    }

    void HoverCard(Border card, EffectsItem it, bool on)
    {
        var p = GalPal();
        card.BorderBrush = on || galleryFocus?.Id == it.Id ? Gb(p.Ring) : Brushes.Transparent;
        card.BorderThickness = new Thickness(on || galleryFocus?.Id == it.Id ? 2 : 0);
        if (!ReduceMotion() && on)
        {
            card.RenderTransform = new TranslateTransform(0, -EffectsTokens.HoverLift);
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 10, Opacity = 0.35 };
        }
        else
        {
            card.RenderTransform = Transform.Identity;
            card.Effect = null;
        }
        if (on)
        {
            PreviewGalleryItem(it, 0.4);
        }
    }

    void ScrubCard(EffectsItem it, double u)
    {
        if (ReduceMotion()) return;
        PreviewGalleryItem(it, Math.Clamp(u, 0, 1));
    }

    void PreviewGalleryItem(EffectsItem it, double u)
    {
        galleryFocus = it;
        if (galleryViewerImage != null) galleryViewerImage.Source = PreviewSource(it, 640, 360, u);
        if (galleryPreviewLabel != null)
        {
            galleryPreviewLabel.Text = GalleryClipPath() == null ? EffectPlaceholder.Hint : it.Cat switch
            {
                EffectsCat.Trans => $"Preview: {it.Name} on your cut",
                EffectsCat.Titles => $"Preview: {it.Name}",
                EffectsCat.Sfx => galleryMuted ? $"Muted: {it.Name}" : $"Playing: {it.Name} {it.Dur:0.0}s (preview volume −16 LUFS)",
                EffectsCat.Looks => $"Preview: {it.Name} on your clip",
                _ => $"Preview: {it.Name} over your clip",
            };
        }
        if (it.Cat == EffectsCat.Sfx && !galleryMuted && !ReduceMotion())
        {
            try { if (Enum.TryParse<SfxKind>(it.EngineId, out var k)) Sfx.Ensure(k, Math.Max(0.15, it.Dur)); } catch { }
        }
        _ = u;
    }

    static UIElement RailContent(EffectsCat id, string label, bool on, EffectsPalette p)
    {
        string glyph = id switch
        {
            EffectsCat.Trans => "\uE945",
            EffectsCat.Titles => "\uE8D2",
            EffectsCat.Sfx => "\uE767",
            EffectsCat.Looks => "\uE790",
            EffectsCat.Over => "\uE81E",
            EffectsCat.Packs => "\uE8F1",
            _ => "\uE734",
        };
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16, Foreground = Gb(on ? p.GoldText : p.Text2), HorizontalAlignment = HorizontalAlignment.Center });
        stack.Children.Add(new TextBlock { Text = label, FontSize = 9.5, FontWeight = on ? FontWeights.Bold : FontWeights.Medium, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.NoWrap, Foreground = Gb(on ? p.GoldText : p.Text2) });
        return stack;
    }

    void ShowPreviewBadge(EffectsPalette p)
    {
        if (galleryPreviewLabel == null)
        {
            galleryPreviewLabel = new TextBlock
            {
                FontSize = 11, Foreground = Gb("#F4EEDF"), Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)),
                Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(12, 10, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            };
        }
        galleryPreviewLabel.Text = galleryFocus == null ? "Hover a card to preview it on your clip" : "Preview: " + galleryFocus.Name;
        if (galleryPreviewLabel.Parent is Panel old) old.Children.Remove(galleryPreviewLabel);
        // The program monitor stays visible to the right of the gallery; the badge sits on the gallery edge.
        if (effectsGallery?.Child is DockPanel dock && !dock.Children.Contains(galleryPreviewLabel))
            dock.Children.Add(galleryPreviewLabel);
        _ = p;
    }

    UIElement BuildViewer(EffectsPalette p)
    {
        var dock = new DockPanel { Background = Brushes.Black };
        var transport = new DockPanel { Height = 40, Margin = new Thickness(12, 0, 12, 0), LastChildFill = true };
        transport.Children.Add(new TextBlock { Text = "00:00:00:12", FontFamily = new FontFamily(EffectsTokens.MonoFont), FontSize = 13, Foreground = Gb(p.GoldText), VerticalAlignment = VerticalAlignment.Center });
        var end = new TextBlock { Text = "00:00:03:00", FontFamily = new FontFamily(EffectsTokens.MonoFont), FontSize = 12, Foreground = Gb(p.Text2), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(end, Dock.Right);
        transport.Children.Add(end);
        var play = new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Gb(p.Gold),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "\uE768", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = Gb(p.OnGold), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        transport.Children.Add(play);
        DockPanel.SetDock(transport, Dock.Bottom);
        dock.Children.Add(transport);

        galleryPreviewLabel = new TextBlock
        {
            Text = GalleryClipPath() == null ? EffectPlaceholder.Hint : galleryFocus == null ? "Hover a card to preview it on your clip" : "Preview: " + galleryFocus.Name,
            FontSize = 11, Foreground = Gb("#F4EEDF"), Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)),
            Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(12, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        galleryViewerImage = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 640, Tag = "fx-viewer" };
        if (galleryFocus != null) galleryViewerImage.Source = PreviewSource(galleryFocus, 640, 360, 0.5);
        var box = new Grid { Background = Brushes.Black };
        box.Children.Add(galleryViewerImage);
        box.Children.Add(galleryPreviewLabel);
        dock.Children.Add(box);
        _ = p;
        return dock;
    }

    UIElement BuildGalleryInspector(EffectsPalette p)
    {
        var it = galleryFocus ?? galleryApplied ?? VisibleItems().FirstOrDefault();
        if (galleryFocus == null && it != null) galleryFocus = it;
        var stack = new StackPanel { Margin = new Thickness(14) };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        head.Children.Add(new TextBlock { Text = it?.Name ?? "Inspector", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Gb(p.Text), VerticalAlignment = VerticalAlignment.Center });
        stack.Children.Add(head);
        if (it == null) return stack;
        var def = EffectLibrary.Find(it.Id);
        stack.Children.Add(new TextBlock { Text = (def?.PackId ?? it.PackId) + " · Free", FontSize = 12, Foreground = Gb(p.Text2), Margin = new Thickness(0, 0, 0, 10) });
        if (it.Cat == EffectsCat.Titles)
        {
            stack.Children.Add(Sec(p, "Style"));
            var styles = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            foreach (var style in EffectsGalleryItems.All.Where(x => x.Cat == EffectsCat.Titles && x.Sub == it.Sub).Take(4))
            {
                bool on = style.Id == it.Id;
                var thumb = new Border
                {
                    Width = 66, Height = 37, CornerRadius = new CornerRadius(8), ClipToBounds = true, Margin = new Thickness(0, 0, 8, 0),
                    BorderBrush = Gb(on ? p.Ring : p.Border), BorderThickness = new Thickness(on ? 2 : 1),
                    Child = CardArt(style, 66, 37),
                };
                styles.Children.Add(thumb);
            }
            stack.Children.Add(styles);
            stack.Children.Add(Sec(p, "Verse"));
            stack.Children.Add(FieldGal(p, "Reference", it.VerseRef ?? "Mark 4:39"));
            var trans = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            trans.Children.Add(new TextBlock { Text = "Translation", Width = 100, Foreground = Gb(p.Text2), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
            var tchips = new WrapPanel();
            tchips.Children.Add(ChipGal(p, "KJV", true, () => { }));
            tchips.Children.Add(ChipGal(p, "WEB", false, () => SetTask("WEB and ASV stay optional; KJV ships in the app", 2000)));
            tchips.Children.Add(ChipGal(p, "ASV", false, () => SetTask("WEB and ASV stay optional; KJV ships in the app", 2000)));
            trans.Children.Add(tchips);
            stack.Children.Add(trans);
            stack.Children.Add(FieldGal(p, "Text", VerseText(it.VerseRef)));
        }
        stack.Children.Add(Sec(p, KindHeading(def?.Category ?? CategoryOf(it.Cat))));
        if (def != null)
        {
            foreach (var param in def.Params)
            {
                if (param.Type is "number" or "seconds" || param.Min != null)
                    stack.Children.Add(ParamSlider(p, param));
                else
                    stack.Children.Add(FieldGal(p, param.Label, param.DefaultText()));
            }
        }
        else if (it.Cat == EffectsCat.Trans)
            stack.Children.Add(FieldGal(p, "Duration", it.Dur.ToString("0.0") + " s"));
        if (it.Cat == EffectsCat.Titles)
        {
            var pos = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
            pos.Children.Add(new TextBlock { Text = "Position", Width = 100, Foreground = Gb(p.Text2), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Width = 54, Height = 38 };
            for (int i = 0; i < 9; i++)
                grid.Children.Add(new Border { Width = 14, Height = 10, Margin = new Thickness(2), CornerRadius = new CornerRadius(3), Background = Gb(i == 6 ? p.Gold : p.Raised), BorderBrush = Gb(i == 6 ? p.Gold : p.Border), BorderThickness = new Thickness(1) });
            pos.Children.Add(grid);
            pos.Children.Add(new TextBlock { Text = "Lower left", Foreground = Gb(p.Text2), FontSize = 11.5, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            stack.Children.Add(pos);
        }
        var apply = GalBtn(p, "Apply", true, () => ApplyGalleryItem(it));
        apply.HorizontalAlignment = HorizontalAlignment.Stretch;
        stack.Children.Add(apply);
        return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    static string CategoryOf(EffectsCat cat) => cat switch
    {
        EffectsCat.Trans => "transition",
        EffectsCat.Titles => "title",
        EffectsCat.Sfx => "sfx",
        EffectsCat.Looks => "effect",
        EffectsCat.Over => "overlay",
        _ => "effect",
    };

    static string KindHeading(string category) => category switch
    {
        "transition" => "Transition",
        "title" => "Title",
        "text-animation" => "Text animation",
        "caption-style" => "Caption style",
        "effect" => "Effect",
        "color-look" => "Look",
        "overlay" => "Overlay",
        "sticker" => "Sticker",
        "sfx" => "Sound",
        _ => "Effect",
    };

    UIElement ParamSlider(EffectsPalette p, EffectParam param)
    {
        double min = ParamNum(param.Min, 0), max = Math.Max(min + 0.01, ParamNum(param.Max, 1));
        double val = param.DefaultNumber();
        bool seconds = param.Unit == "s" || param.Type == "seconds" || param.Label.Contains("Duration");
        string shown = (seconds ? val.ToString("0.0") : val.ToString("0.##")) + (seconds ? " s" : string.IsNullOrWhiteSpace(param.Unit) ? "" : " " + param.Unit);
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4), MinHeight = 30 };
        row.Children.Add(new TextBlock { Text = param.Label, Width = 100, FontSize = 11.5, Foreground = Gb(p.Text2), VerticalAlignment = VerticalAlignment.Center });
        var value = new TextBlock { Text = shown, Width = 62, FontSize = 11.5, Foreground = Gb(p.Text), TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(value);
        var sl = GoldSlider(p);
        sl.Minimum = min;
        sl.Maximum = max;
        sl.Value = Math.Clamp(val, min, max);
        row.Children.Add(sl);
        return row;
    }

    static double ParamNum(System.Text.Json.JsonElement? el, double fallback) =>
        el is { } d && d.ValueKind == System.Text.Json.JsonValueKind.Number ? d.GetDouble() : fallback;

    UIElement BuildStore(EffectsPalette p)
    {
        galleryPackId = "scripture-essentials";
        return BuildPackPage(p);
    }

    UIElement BuildPackPage(EffectsPalette p)
    {
        var libPack = EffectLibrary.AllPacks.FirstOrDefault(x => x.Id == galleryPackId)
            ?? EffectLibrary.AllPacks.First(x => x.Id == "scripture-essentials");
        var pack = EffectsCatalog.StarterCatalog.Of(libPack.Id) ?? new PackManifest
        {
            Id = libPack.Id, Name = libPack.Name, Blurb = libPack.Blurb, Builtin = true, Creator = libPack.Creator, Items = libPack.Items,
        };
        pack.Name = libPack.Name;
        pack.Blurb = libPack.Blurb;
        pack.Items = libPack.Items;
        pack.Creator = libPack.Creator;
        var row = new Grid { Background = Gb(p.Bg) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(EffectsTokens.PackAboutWidth) });

        var left = new DockPanel();
        var rail = BuildRail(p);
        DockPanel.SetDock(rail, Dock.Left);
        left.Children.Add(rail);
        var body = new StackPanel { Margin = new Thickness(14) };
        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        chips.Children.Add(new TextBlock { Text = "Packs", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Gb(p.Text), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        foreach (var c in new[] { "Featured", "Ministry", "Transitions", "Sound", "Overlays" })
            chips.Children.Add(ChipGal(p, c, c == "Featured", () => { }));
        int installed = PackStore.InstalledIds().Count();
        chips.Children.Add(ChipGal(p, "Installed · " + installed, false, () => { }));
        var packSearch = SearchBox(p, "Search packs");
        if (packSearch.Tag is Border packChrome) chips.Children.Add(packChrome);
        body.Children.Add(chips);

        var hero = new Border { Height = 250, CornerRadius = new CornerRadius(14), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 12) };
        var heroGrid = new Grid();
        heroGrid.Children.Add(PackHeroArt(pack, 960, 250));
        heroGrid.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(220, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 0) });
        var heroText = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(22, 0, 22, 20) };
        heroText.Children.Add(Badge(p, "FREE", p.Success));
        heroText.Children.Add(new TextBlock { Text = pack.Name, FontFamily = new FontFamily(EffectsTokens.DisplayFont), FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = Gb("#FFF8E7"), Margin = new Thickness(0, 8, 0, 0) });
        heroText.Children.Add(new TextBlock { Text = pack.Blurb, FontSize = 13, Foreground = Gb("#E9DFC4"), TextWrapping = TextWrapping.Wrap, MaxWidth = 440 });
        var st = PackStore.StateOf(pack.Id);
        if (st is PackInstallState.Installed or PackInstallState.Builtin)
            heroText.Children.Add(GalBtn(p, "Installed", false, () => { }));
        else if (st == PackInstallState.Downloading)
            heroText.Children.Add(new TextBlock { Text = $"{PackStore.ProgressOf(pack.Id) * 100:0}%", Foreground = Gb("#FFF8E7"), Margin = new Thickness(0, 8, 0, 0) });
        else
        {
            var get = GalBtn(p, "Get free pack", true, () => _ = GetPackAsync(pack.Id));
            get.HorizontalAlignment = HorizontalAlignment.Left;
            heroText.Children.Add(get);
        }
        heroGrid.Children.Add(heroText);
        hero.Child = heroGrid;
        body.Children.Add(hero);
        int included = EffectsGalleryItems.InPack(pack.Id).Count();
        body.Children.Add(new TextBlock { Text = "INCLUDED · " + included + " ITEMS", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Gb(p.Text2), Margin = new Thickness(0, 0, 0, 8) });
        var items = new WrapPanel();
        foreach (var it in EffectsGalleryItems.InPack(pack.Id).Take(6)) items.Children.Add(BuildCard(p, it, 160));
        body.Children.Add(items);
        left.Children.Add(new ScrollViewer { Content = body });
        var leftPane = PaneGal(p, left);
        Grid.SetColumn(leftPane, 0); row.Children.Add(leftPane);

        var about = new StackPanel { Margin = new Thickness(14) };
        about.Children.Add(new TextBlock { Text = "About this pack", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Gb(p.Text), Margin = new Thickness(0, 0, 0, 10) });
        void Row(string k, string v)
        {
            var d = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            d.Children.Add(new TextBlock { Text = k, Width = 70, Foreground = Gb(p.Text2), FontSize = 12 });
            d.Children.Add(new TextBlock { Text = v, Foreground = Gb(p.Text), FontSize = 12, TextWrapping = TextWrapping.Wrap });
            about.Children.Add(d);
        }
        Row("Items", pack.Items + " (titles, transitions, verse cards)");
        Row("Size", pack.Builtin ? "Installed" : (pack.SizeBytes > 0 ? pack.SizeLabel : "In-app") + " download");
        Row("Works in", "All three layouts, Windows");
        Row("Formats", "16:9, 9:16 and 1:1 versions");
        Row("License", pack.License.Summary);
        Row("Creator", pack.Creator);
        Row("Price", "Free");
        about.Children.Add(new TextBlock { Text = "More from " + pack.Creator, FontWeight = FontWeights.Bold, Foreground = Gb(p.Text), Margin = new Thickness(0, 8, 0, 8) });
        foreach (var x in EffectLibrary.AllPacks.Where(x => x.Id != pack.Id).Take(3))
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 6), Cursor = Cursors.Hand };
            var thumbItem = EffectsGalleryItems.InPack(x.Id).FirstOrDefault() ?? EffectsGalleryItems.All[0];
            var thumb = new Border { Width = 52, Height = 29, CornerRadius = new CornerRadius(6), ClipToBounds = true, Margin = new Thickness(0, 0, 8, 0), Child = CardArt(thumbItem, 52, 29) };
            DockPanel.SetDock(thumb, Dock.Left);
            line.Children.Add(thumb);
            var free = Badge(p, "FREE", p.Success);
            DockPanel.SetDock(free, Dock.Right);
            line.Children.Add(free);
            line.Children.Add(new TextBlock { Text = x.Name, Foreground = Gb(p.Text), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            var id = x.Id;
            line.MouseLeftButtonDown += (_, _) => { galleryPackId = id; RebuildGallery(); };
            about.Children.Add(line);
        }
        var aboutPane = PaneGal(p, about);
        Grid.SetColumn(aboutPane, 2); row.Children.Add(aboutPane);
        return row;
    }

    async Task GetPackAsync(string id)
    {
        galleryLoading = true; RebuildGallery();
        var err = await PackStore.InstallAsync(id, new Progress<double>(_ => { }));
        galleryLoading = false;
        if (err != null) SetTask(err, 4000);
        else { ShowToast("Installed " + (EffectsCatalog.StarterCatalog.Of(id)?.Name ?? id)); }
        RebuildGallery();
    }

    internal void ApplyGalleryItem(EffectsItem it)
    {
        if (!PackStore.Installed(it.PackId))
        {
            _ = GetPackAsync(it.PackId);
            return;
        }
        switch (it.Engine)
        {
            case EffectsEngine.Transition:
                ApplyLibrary(Library.All.FirstOrDefault(x => x.Kind == LibKind.Transition && (x.Name == it.Name || x.TransKind == it.EngineId))
                    ?? new LibItem { Name = it.Name, Kind = LibKind.Transition, TransKind = it.EngineId, Dur = it.Dur, Sfx = it.HasSound ? SfxKind.WhooshAir : SfxKind.None });
                break;
            case EffectsEngine.Sound:
                if (Enum.TryParse<SfxKind>(it.EngineId, out var sk)) Library.PlaceSfx(ed, sk, ed.Time, Math.Max(0.15, it.Dur));
                SetTask($"“{it.Name}” at the playhead", 3000);
                break;
            case EffectsEngine.Graphic:
                EnsureExtraTemplates();
                if (GraphicLibrary.All.FirstOrDefault(g => g.Name == it.EngineId) is { } g)
                {
                    var clip = ed.AddGraphic(g);
                    if (clip != null && it.VerseRef != null)
                    {
                        clip.Text = VerseText(it.VerseRef);
                        ed.Touch();
                    }
                }
                break;
            case EffectsEngine.Look:
                ApplyLibrary(Library.All.FirstOrDefault(x => x.Kind == LibKind.Look && x.Name == it.EngineId)
                    ?? Library.All.First(x => x.Kind == LibKind.Look));
                break;
            case EffectsEngine.ColorLook:
                var clips = ed.Clips.Where(c => ed.IsSel(c) && c.Kind is ClipKind.Video or ClipKind.Image).ToList();
                if (clips.Count == 0) clips = ed.Clips.Where(c => c.Kind is ClipKind.Video or ClipKind.Image).Take(1).ToList();
                if (clips.Count == 0) { SetTask("Select a video clip for this look", 3000); return; }
                ed.Edit(() => { foreach (var c in clips) { c.Grade ??= new ColorGrade(); c.Grade.Look = it.EngineId; } }, "Look");
                break;
            case EffectsEngine.Overlay:
                PlaceOverlay(it);
                break;
        }
        galleryApplied = it;
        RememberRecent(it.Id);
        ShowToast("Added " + it.Name);
        RebuildGallery();
    }

    void PlaceOverlay(EffectsItem it)
    {
        string path = OverlayGen.Ensure(it);
        if (!File.Exists(path)) { SetTask("Could not build the overlay", 3000); return; }
        var media = ed.Media.FirstOrDefault(m => m.Path == path);
        if (media == null)
        {
            media = new MediaItem { Path = path, Type = ClipKind.Video, Duration = Math.Max(1, it.Dur), Width = 1280, Height = 720, HasAudio = false, DisplayName = it.Name };
            ed.Media.Add(media);
        }
        int row = Tracks.VideoRows.Skip(1).FirstOrDefault(r => !ed.Locked(r), Tracks.V1);
        ed.DropMedia(media, row, ed.Time, false, true, false);
        SetTask($"“{it.Name}” over the clip", 3000);
    }

    internal bool HandleEffectsKey(Key key, ModifierKeys mods)
    {
        if (!EffectsGalleryOpen) return false;
        bool ctrl = mods.HasFlag(ModifierKeys.Control), alt = mods.HasFlag(ModifierKeys.Alt), shift = mods.HasFlag(ModifierKeys.Shift);
        if (key == Key.Escape) { if (galleryInspector) { galleryInspector = false; RebuildGallery(); } else CloseEffectsGallery(); return true; }
        if (ctrl && key == Key.F) { gallerySearch?.Focus(); gallerySearch?.SelectAll(); return true; }
        if (alt && key is >= Key.D1 and <= Key.D5)
        {
            galleryCat = (EffectsCat)(key - Key.D1);
            gallerySub = "All"; galleryPackId = null; RebuildGallery(); return true;
        }
        if (key == Key.Enter && galleryFocus != null) { ApplyGalleryItem(galleryFocus); return true; }
        if (key == Key.P && galleryFocus != null) { PreviewGalleryItem(galleryFocus, 0.5); return true; }
        if (shift && key == Key.F && galleryFocus != null) { ToggleFav(galleryFocus); return true; }
        if (alt && key == Key.D && galleryFocus is { Engine: EffectsEngine.Transition }) { SetTask("Default transition: " + galleryFocus.Name, 2000); return true; }
        if (key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)
        {
            MoveFocus(key); return true;
        }
        return false;
    }

    void MoveFocus(Key key)
    {
        var items = VisibleItems().ToList();
        if (items.Count == 0) return;
        int i = galleryFocus == null ? 0 : Math.Max(0, items.FindIndex(x => x.Id == galleryFocus.Id));
        i = key switch
        {
            Key.Right or Key.Down => Math.Min(items.Count - 1, i + 1),
            Key.Left or Key.Up => Math.Max(0, i - 1),
            Key.Home => 0,
            Key.End => items.Count - 1,
            _ => i,
        };
        galleryFocus = items[i];
        RebuildGallery();
    }

    void ToggleFav(EffectsItem it)
    {
        galleryFavs ??= new HashSet<string>(StringComparer.Ordinal);
        if (!galleryFavs.Add(it.Id)) galleryFavs.Remove(it.Id);
        S.LibraryFavorites = galleryFavs.OrderBy(x => x).ToList();
        AppSettings.Save();
        RebuildGallery();
    }

    void RememberRecent(string id)
    {
        galleryRecents.Remove(id);
        galleryRecents.Insert(0, id);
        while (galleryRecents.Count > 12) galleryRecents.RemoveAt(galleryRecents.Count - 1);
        S.LibraryRecents = galleryRecents.ToList();
        AppSettings.Save();
    }

    internal void DropEffectsItem(string id, double time)
    {
        if (EffectsGalleryItems.Find(id) is not { } it) return;
        ed.Seek(time);
        ApplyGalleryItem(it);
    }

    void ShowToast(string text)
    {
        var p = GalPal();
        galleryToast = new Border
        {
            Background = Gb(p.Raised), BorderBrush = Gb(p.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(EffectsTokens.CardRadius), Padding = new Thickness(12, 8, 12, 8),
            MinWidth = 280, MaxWidth = 520,
            Child = new TextBlock { Text = text + "    Undo  Ctrl+Z", Foreground = Gb(p.Text), FontSize = 12.5, TextWrapping = TextWrapping.Wrap },
        };
        if (!ReduceMotion())
        {
            galleryToast.Opacity = 0;
            galleryToast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)));
        }
    }

    TextBox SearchBox(EffectsPalette p, string placeholder)
    {
        var box = new TextBox
        {
            Height = EffectsTokens.SearchHeight, Text = galleryQuery,
            Background = Brushes.Transparent, Foreground = Gb(p.Text), BorderThickness = new Thickness(0),
            Padding = new Thickness(8, 4, 8, 4), VerticalContentAlignment = VerticalAlignment.Center,
        };
        var hint = new TextBlock { Text = placeholder, Foreground = Gb(p.Text2), FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Visibility = string.IsNullOrEmpty(galleryQuery) ? Visibility.Visible : Visibility.Collapsed };
        var host = new Grid { Width = 220, Height = EffectsTokens.SearchHeight };
        host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        host.ColumnDefinitions.Add(new ColumnDefinition());
        host.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = new TextBlock { Text = "\uE721", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Foreground = Gb(p.Text2), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var shortcut = new TextBlock { Text = "Ctrl+F", FontSize = 10, Foreground = Gb(p.Text2), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        Grid.SetColumn(box, 1);
        Grid.SetColumn(hint, 1);
        Grid.SetColumn(shortcut, 2);
        var chrome = new Border { Background = Gb(p.Raised), BorderBrush = Gb(string.IsNullOrEmpty(galleryQuery) ? p.Border : p.Gold), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(EffectsTokens.ControlRadius), Child = host };
        host.Children.Add(icon);
        host.Children.Add(box);
        host.Children.Add(hint);
        host.Children.Add(shortcut);
        AutomationProperties.SetName(box, "Search effects");
        box.TextChanged += (_, _) => { galleryQuery = box.Text ?? ""; RebuildGalleryKeepSearch(); };
        box.Tag = chrome;
        return box;
    }

    void RebuildGalleryKeepSearch()
    {
        string q = galleryQuery;
        RebuildGallery();
        if (gallerySearch != null) { gallerySearch.Text = q; gallerySearch.CaretIndex = q.Length; gallerySearch.Focus(); }
    }

    Button GalBtn(EffectsPalette p, string label, bool primary, Action click)
    {
        var b = new Button
        {
            Content = label, Height = 30, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 8, 8, 0),
            Background = Gb(primary ? p.Gold : p.Raised), Foreground = Gb(primary ? p.OnGold : p.Text),
            BorderBrush = Gb(primary ? p.Gold : p.Border), BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand, FontWeight = FontWeights.SemiBold, FontSize = 12.5,
        };
        b.Click += (_, _) => click();
        AutomationProperties.SetName(b, label);
        return b;
    }

    Border ChipGal(EffectsPalette p, string label, bool on, Action click)
    {
        var chip = new Border
        {
            Height = EffectsTokens.ChipHeight, CornerRadius = new CornerRadius(EffectsTokens.ChipRadius),
            Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 6, 0),
            Background = Gb(on ? p.Surface : p.Surface), BorderBrush = Gb(on ? p.Gold : p.Border), BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand, Child = new TextBlock { Text = label, FontSize = 11.5, Foreground = Gb(on ? p.GoldText : p.Text), VerticalAlignment = VerticalAlignment.Center, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal },
        };
        chip.MouseLeftButtonDown += (_, _) => click();
        AutomationProperties.SetName(chip, label);
        return chip;
    }

    Border Badge(EffectsPalette p, string text, string color) => new()
    {
        Height = 16, CornerRadius = new CornerRadius(EffectsTokens.BadgeRadius), Padding = new Thickness(5, 0, 5, 0), Margin = new Thickness(0, 0, 4, 0),
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
        Background = new SolidColorBrush(Color.FromArgb(200, 13, 11, 8)),
        Child = new TextBlock { Text = text, FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = Gb(color == p.Success ? "#7ED29A" : "#FFF8E7"), VerticalAlignment = VerticalAlignment.Center },
    };

    UIElement RecentChip(EffectsPalette p, EffectsItem it)
    {
        var b = new Border
        {
            Background = Gb(p.Raised), BorderBrush = Gb(p.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(4, 4, 8, 4), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand,
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new Border { Width = 40, Height = 23, CornerRadius = new CornerRadius(6), ClipToBounds = true, Margin = new Thickness(0, 0, 6, 0), Child = CardArt(it, 40, 23) });
        row.Children.Add(new TextBlock { Text = it.Name, FontSize = 11, Foreground = Gb(p.Text), MaxWidth = 90, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        b.Child = row;
        b.MouseLeftButtonDown += (_, _) => { galleryFocus = it; ApplyGalleryItem(it); };
        return b;
    }

    UIElement EmptyState(EffectsPalette p)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(18) };
        stack.Children.Add(new TextBlock { Text = "Nothing matches “" + galleryQuery + "”", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Gb(p.Text), TextAlignment = TextAlignment.Center });
        stack.Children.Add(new TextBlock { Text = "Try a shorter word, or search packs.", FontSize = 12, Foreground = Gb(p.Text2), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 8) });
        stack.Children.Add(GalBtn(p, "Search packs", true, () => { galleryCat = EffectsCat.Packs; RebuildGallery(); }));
        stack.Children.Add(GalBtn(p, "Clear filters", false, () => { galleryQuery = ""; gallerySub = "All"; RebuildGallery(); }));
        return stack;
    }

    UIElement SkeletonGrid(EffectsPalette p, int cols, double cardW)
    {
        var wrap = new WrapPanel();
        for (int i = 0; i < cols * 2; i++)
        {
            var sk = new Border { Width = cardW, Height = cardW * 9 / 16, CornerRadius = new CornerRadius(12), Background = Gb(p.Border), Margin = new Thickness(0, 0, 14, 12) };
            wrap.Children.Add(sk);
        }
        return wrap;
    }

    Border OfflineBanner(EffectsPalette p) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb(30, 255, 138, 122)),
        CornerRadius = new CornerRadius(EffectsTokens.ControlRadius), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 10),
        Child = new TextBlock { Text = "You're offline. Installed items still work. Cloud items and pack previews come back when you reconnect.", Foreground = Gb(p.Text), FontSize = 11.5, TextWrapping = TextWrapping.Wrap },
    };

    UIElement Sec(EffectsPalette p, string t) => new TextBlock { Text = t, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Gb(p.Text), Margin = new Thickness(0, 8, 0, 6) };

    UIElement FieldGal(EffectsPalette p, string label, string val)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        row.Children.Add(new TextBlock { Text = label, Width = 100, Foreground = Gb(p.Text2), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
        var box = new TextBox { Text = val, MinHeight = label == "Text" ? 52 : 30, TextWrapping = label == "Text" ? TextWrapping.Wrap : TextWrapping.NoWrap, AcceptsReturn = label == "Text", Background = Gb(p.Raised), Foreground = Gb(p.Text), BorderBrush = Gb(p.Border), Padding = new Thickness(8, 4, 8, 4) };
        AutomationProperties.SetName(box, label);
        box.LostFocus += (_, _) => EditGalleryParam(label, box.Text);
        row.Children.Add(box);
        return row;
    }

    UIElement SliderGal(EffectsPalette p, string label, string val)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        row.Children.Add(new TextBlock { Text = label, Width = 100, Foreground = Gb(p.Text2), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
        var sl = GoldSlider(p);
        AutomationProperties.SetName(sl, label);
        sl.ValueChanged += (_, _) => EditGalleryParam(label, sl.Value.ToString("0"));
        row.Children.Add(sl);
        _ = val;
        return row;
    }

    internal void EditGalleryParam(string label, string value)
    {
        var clip = ed.Selected ?? ed.Clips.LastOrDefault(c => c.Kind == ClipKind.Text);
        if (clip == null) return;
        ed.Edit(() =>
        {
            if (label == "Text") clip.Text = value;
            else if (label == "Reference" && galleryApplied != null) galleryApplied.VerseRef = value;
            else if (label == "Text size" && clip.Style != null && double.TryParse(value, out var sz)) clip.Style.Size = Math.Clamp(sz, 12, 120);
            else if (label == "Duration" && galleryApplied is { Engine: EffectsEngine.Transition } && double.TryParse(value.Replace(" s", ""), out var d))
                galleryApplied.Dur = d;
        }, "Effect parameter");
    }

    static string VerseText(string? r)
    {
        if (r == null) return "Peace, be still.";
        var v = Gospel.Verses.FirstOrDefault(x => x.Ref.Equals(r, StringComparison.OrdinalIgnoreCase));
        if (v.Ref != null) return v.Text;
        if (r.Contains("Mark 4:39")) return "Peace, be still. And the wind ceased, and there was a great calm.";
        return r;
    }

    static bool extraTemplates;
    static void EnsureExtraTemplates()
    {
        if (extraTemplates) return;
        extraTemplates = true;
        void Add(string name, string cat, string text, double size)
        {
            if (GraphicLibrary.BuiltIn.Any(g => g.Name == name)) return;
            GraphicLibrary.BuiltIn.Add(new GraphicTemplate
            {
                Name = name, Category = cat, BuiltIn = true,
                Clip = new Clip { Kind = ClipKind.Text, Text = text, Dur = 6, Style = new TextStyle { Font = "Georgia", Size = size, Weight = 600, Fill = "#FFFFFFFF", Align = "Center" } },
            });
        }
        Add("Series title", "Sermon series", "Grace in the Storm", 64);
        Add("Point title", "Sermon series", "Not too small", 56);
        Add("Series bumper", "Sermon series", "A SERIES IN MARK", 28);
        Add("Series end card", "Sermon series", "Next steps", 42);
        Add("Verse card, linen", "Gospel", "Be still, and know that I am God.", 32);
        Add("Verse card, storm", "Gospel", "Peace, be still.", 36);
        Add("Scripture full screen", "Gospel", "Peace, be still.", 48);
        Add("Reference bug", "Gospel", "MARK 4:39 KJV", 18);
    }

    internal Button EffectsEntryButton(DesktopPalette pal)
    {
        var p = GalPal();
        var btn = new Button
        {
            Height = 30, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 8, 0),
            Background = EffectsGalleryOpen ? Gb(p.Gold) : Gb(pal.Raised),
            Foreground = Gb(EffectsGalleryOpen ? p.OnGold : pal.Text),
            BorderBrush = Gb(EffectsGalleryOpen ? p.Gold : pal.Border), BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand, FontWeight = FontWeights.SemiBold, FontSize = 12.5,
            Content = "Effects  " + Keymap.Text("view.effects"),
        };
        AutomationProperties.SetName(btn, "Effects");
        btn.Click += (_, _) => ToggleEffectsGallery();
        return btn;
    }

    static Slider GoldSlider(EffectsPalette p)
    {
        var sl = new Slider { Minimum = 0, Maximum = 100, Value = 55, Height = 22, VerticalAlignment = VerticalAlignment.Center };
        string xaml =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>" +
            "<Grid><Border Height='4' CornerRadius='2' Background='" + p.Border + "' VerticalAlignment='Center'/>" +
            "<Track x:Name='PART_Track'>" +
            "<Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge'><RepeatButton.Template>" +
            "<ControlTemplate TargetType='RepeatButton'><Border Height='4' CornerRadius='2' Background='" + p.Gold + "'/></ControlTemplate>" +
            "</RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>" +
            "<Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge'><RepeatButton.Template>" +
            "<ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>" +
            "</RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>" +
            "<Track.Thumb><Thumb Width='14' Height='14'><Thumb.Template>" +
            "<ControlTemplate TargetType='Thumb'><Ellipse Width='14' Height='14' Fill='" + p.Surface + "' Stroke='" + p.Gold + "' StrokeThickness='2'/></ControlTemplate>" +
            "</Thumb.Template></Thumb></Track.Thumb>" +
            "</Track></Grid></ControlTemplate>";
        sl.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        return sl;
    }

    UIElement BuildStatesGrid(EffectsPalette p)
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Background = Gb(p.Bg) };
        grid.Children.Add(StateCell(p, "Empty: no results", EmptyStateBody(p)));
        grid.Children.Add(StateCell(p, "Loading", SkeletonGrid(p, 2, 120)));
        grid.Children.Add(StateCell(p, "Downloading a pack", DownloadState(p)));
        grid.Children.Add(StateCell(p, "Offline", OfflineState(p)));
        return new Border { Background = Gb(p.Bg), Padding = new Thickness(4), Child = grid };
    }

    UIElement StateCell(EffectsPalette p, string title, UIElement body)
    {
        var stack = new DockPanel { Margin = new Thickness(0, 0, 14, 0) };
        var lab = new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Gb(p.Text2), Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(lab, Dock.Top);
        stack.Children.Add(lab);
        stack.Children.Add(PaneGal(p, body));
        return stack;
    }

    UIElement EmptyStateBody(EffectsPalette p)
    {
        var stack = new StackPanel { Margin = new Thickness(12) };
        stack.Children.Add(new Border
        {
            Height = EffectsTokens.SearchHeight, CornerRadius = new CornerRadius(EffectsTokens.ControlRadius),
            BorderBrush = Gb(p.Gold), BorderThickness = new Thickness(1), Background = Gb(p.Raised),
            Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(0, 0, 0, 8),
            Child = new TextBlock { Text = "baptism water", Foreground = Gb(p.Text), FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
        });
        stack.Children.Add(EmptyState(p));
        return stack;
    }

    UIElement DownloadState(EffectsPalette p)
    {
        var pack = EffectsCatalog.StarterCatalog.Of("scripture-essentials")!;
        var stack = new StackPanel { Margin = new Thickness(12) };
        stack.Children.Add(new TextBlock { Text = pack.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Gb(p.Text) });
        stack.Children.Add(new TextBlock { Text = "62% · checking SHA-256 before use", FontSize = 11, Foreground = Gb(p.Text2), Margin = new Thickness(0, 2, 0, 8) });
        var bar = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Gb(p.Border), Margin = new Thickness(0, 0, 0, 8) };
        bar.Child = new Border { Width = 140, Height = 6, CornerRadius = new CornerRadius(3), Background = Gb(p.Gold), HorizontalAlignment = HorizontalAlignment.Left };
        stack.Children.Add(bar);
        foreach (var it in EffectsCatalog.InPack(pack.Id).Take(5))
            stack.Children.Add(new TextBlock { Text = it.Name, FontSize = 12, Foreground = Gb(p.Text), Margin = new Thickness(0, 0, 0, 4) });
        stack.Children.Add(new TextBlock { Text = "Each item works as soon as it finishes. Files are checked (SHA-256) before use, like app updates.", FontSize = 11, Foreground = Gb(p.Text2), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        return stack;
    }

    UIElement OfflineState(EffectsPalette p)
    {
        var stack = new StackPanel { Margin = new Thickness(10) };
        stack.Children.Add(OfflineBanner(p));
        foreach (var it in EffectsGalleryItems.All.Where(i => i.Cat == EffectsCat.Trans).Take(5))
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            line.Children.Add(new TextBlock { Text = it.Name, Foreground = Gb(p.Text), FontSize = 12 });
            if (!PackStore.Installed(it.PackId))
                line.Children.Add(new TextBlock { Text = "Needs internet", Foreground = Gb(p.Text2), FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Right });
            stack.Children.Add(line);
        }
        return stack;
    }
}
