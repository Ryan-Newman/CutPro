using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
namespace CutPro;

/// <summary>Effects pack browser (MotionDuck-style): branded header, icon filters, search, count badge,
/// full-bleed black preview grid with hover animation, drag / double-click apply, favorites.</summary>
public partial class MainWindow
{
    string libraryPack = "All";
    double libraryTile = 132;
    HashSet<string>? libraryFavs;
    ToggleButton? libraryPackActive;
    bool libraryChromeReady;

    void LibraryFilter_Changed(object s, RoutedEventArgs e) => BuildEffectsList();

    HashSet<string> LibFavs()
    {
        if (libraryFavs != null) return libraryFavs;
        libraryFavs = new HashSet<string>(AppSettings.Current.LibraryFavorites ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        return libraryFavs;
    }

    void SaveLibFavs()
    {
        AppSettings.Current.LibraryFavorites = LibFavs().OrderBy(x => x).ToList();
        AppSettings.Save();
    }

    void EnsureLibraryChrome()
    {
        if (libraryChromeReady) return;
        libraryChromeReady = true;

        libraryTile = LibraryZoom.Value;
        LibraryZoom.ValueChanged += (_, _) =>
        {
            libraryTile = LibraryZoom.Value;
            BuildEffectsList();
        };

        void Tab(string pack, string glyph, string tip)
        {
            var tb = new ToggleButton
            {
                Content = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13 },
                Width = 30, Height = 28, Margin = new Thickness(0, 0, 2, 0), Cursor = Cursors.Hand,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0, 0, 0, 2),
                BorderBrush = Brushes.Transparent, ToolTip = tip, Tag = pack,
            };
            tb.Checked += (_, _) =>
            {
                if (libraryPackActive != null && libraryPackActive != tb) libraryPackActive.IsChecked = false;
                libraryPackActive = tb;
                tb.SetResourceReference(Control.BorderBrushProperty, "B.Accent");
                libraryPack = pack;
                SyncLibraryCats();
                BuildEffectsList();
            };
            tb.Unchecked += (_, _) =>
            {
                if (libraryPackActive == tb) tb.IsChecked = true; // keep one selected
                else tb.BorderBrush = Brushes.Transparent;
            };
            LibraryPackTabs.Children.Add(tb);
            if (pack == "All") { tb.IsChecked = true; libraryPackActive = tb; tb.SetResourceReference(Control.BorderBrushProperty, "B.Accent"); }
        }

        Tab("All", "\uE8A9", "All items");
        Tab("Transitions", "\uE8B2", "Transitions");
        Tab("Titles", "\uE8D2", "Titles & graphics");
        Tab("Sounds", "\uE8D6", "Sound effects");
        Tab("Looks", "\uE790", "Looks");
        Tab("Favorites", "\uE734", "Favorites");
        SyncLibraryCats();
        int lastCols = -1;
        EffectsView.SizeChanged += (_, _) =>
        {
            if (!EffectsView.IsVisible) return;
            int cols = Math.Max(2, (int)Math.Floor(Math.Max(200, EffectsView.ActualWidth - 24) / (libraryTile + 6)));
            if (cols != lastCols) { lastCols = cols; BuildEffectsList(); }
        };
    }

    void FillLibraryCats() => EnsureLibraryChrome();

    void SyncLibraryCats()
    {
        string keep = LibraryCat.SelectedItem as string ?? "All";
        LibraryCat.SelectionChanged -= LibraryCat_Changed;
        LibraryCat.Items.Clear();
        var cats = libraryPack switch
        {
            "Transitions" => Library.All.Where(i => i.Kind == LibKind.Transition).Select(i => i.Category).Distinct(),
            "Titles" => Library.All.Where(i => i.Kind == LibKind.Graphic).Select(i => i.Category).Distinct(),
            "Sounds" => new[] { "Sound effects" },
            "Looks" => new[] { "Looks" },
            "Favorites" => Array.Empty<string>(),
            _ => Library.All.Select(i => i.Category).Distinct(),
        };
        LibraryCat.Items.Add("All");
        foreach (var c in cats.OrderBy(x => x)) LibraryCat.Items.Add(c);
        LibraryCat.SelectedItem = LibraryCat.Items.Contains(keep) ? keep : "All";
        LibraryCat.Visibility = libraryPack is "Favorites" or "Sounds" or "Looks" ? Visibility.Collapsed : Visibility.Visible;
        LibraryCat.SelectionChanged += LibraryCat_Changed;
    }

    void LibraryCat_Changed(object s, SelectionChangedEventArgs e) => BuildEffectsList();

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

    static bool MatchesPack(LibItem i, string pack) => pack switch
    {
        "Transitions" => i.Kind == LibKind.Transition,
        "Titles" => i.Kind == LibKind.Graphic,
        "Sounds" => i.Kind == LibKind.Sound,
        "Looks" => i.Kind == LibKind.Look,
        "Favorites" => true, // filtered by fav set below
        _ => true,
    };

    /// <summary>Rebuild the pack grid: category shelves of full-bleed preview tiles.</summary>
    void BuildEffectsList()
    {
        FillLibraryCats();
        EffectsList.Children.Clear();
        string q = LibrarySearch.Text ?? "";
        string cat = LibraryCat.SelectedItem as string ?? "All";
        var favs = LibFavs();

        var items = Library.All
            .Where(i => MatchesPack(i, libraryPack))
            .Where(i => libraryPack != "Favorites" || favs.Contains(i.Id))
            .Where(i => cat == "All" || i.Category == cat)
            .Where(i => i.Matches(q))
            .ToList();

        LibraryCountLabel.Text = libraryPack switch
        {
            "Titles" => $"{items.Count} Titles",
            "Transitions" => $"{items.Count} Transitions",
            "Sounds" => $"{items.Count} Sounds",
            "Looks" => $"{items.Count} Looks",
            "Favorites" => $"{items.Count} Favorites",
            _ => $"{items.Count} Items",
        };

        if (items.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = libraryPack == "Favorites" ? Loc.T("Star items to collect them here.") : Loc.T("Nothing matches."),
                Margin = new Thickness(12, 16, 12, 12), Opacity = 0.65, TextWrapping = TextWrapping.Wrap,
            };
            EffectsList.Children.Add(empty);
        }
        else
        {
            string? last = null;
            UniformGrid? grid = null;
            int cols = Math.Max(2, (int)Math.Floor(Math.Max(200, EffectsList.ActualWidth > 0 ? EffectsList.ActualWidth : SideCard.ActualWidth - 24) / (libraryTile + 6)));
            if (cols < 2) cols = 2;

            foreach (var item in items)
            {
                string shelf = libraryPack is "All" or "Transitions" or "Titles" ? item.Category : "";
                if (shelf != last)
                {
                    last = shelf;
                    if (!string.IsNullOrEmpty(shelf))
                    {
                        var head = new DockPanel { Margin = new Thickness(4, 10, 4, 6) };
                        head.Children.Add(new TextBlock { Text = shelf, FontWeight = FontWeights.SemiBold, FontSize = 12, Opacity = 0.9 });
                        var count = new Border
                        {
                            CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(8, 0, 0, 0),
                            VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock
                            {
                                Text = items.Count(x => x.Category == shelf).ToString(), FontSize = 10, Opacity = 0.85,
                            },
                        };
                        count.SetResourceReference(Border.BackgroundProperty, "B.Strip");
                        head.Children.Add(count);
                        EffectsList.Children.Add(head);
                    }
                    grid = new UniformGrid { Columns = cols, Margin = new Thickness(2, 0, 2, 4) };
                    EffectsList.Children.Add(grid);
                }
                grid ??= new UniformGrid { Columns = cols, Margin = new Thickness(2, 0, 2, 4) };
                if (grid.Parent == null) EffectsList.Children.Add(grid);
                grid.Children.Add(LibraryCard(item));
            }
        }

        if (libraryPack is "All" && cat is "All" or "Classic")
        {
            BuildTransPresetList();
            BuildPresetList();
        }
    }

    FrameworkElement LibraryCard(LibItem item)
    {
        double size = libraryTile;
        var card = new Border
        {
            Width = size, Height = size * 0.72, Margin = new Thickness(3), Cursor = Cursors.Hand,
            CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), ClipToBounds = true,
            ToolTip = item.Name + (string.IsNullOrEmpty(item.Help) ? "" : "\n" + item.Help),
            Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x0A, 0x0E)),
        };
        card.SetResourceReference(Border.BorderBrushProperty, "B.Border");

        var preview = new Image
        {
            Source = LibPreview.Still(item), Stretch = Stretch.UniformToFill,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
        };

        // Name / badge overlays — appear on hover (MotionDuck tiles are preview-first)
        var nameBar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)),
            Padding = new Thickness(8, 5, 8, 6), VerticalAlignment = VerticalAlignment.Bottom,
            Opacity = 0,
        };
        var nameCol = new StackPanel();
        nameCol.Children.Add(new TextBlock
        {
            Text = item.Name, FontWeight = FontWeights.SemiBold, FontSize = 11, Foreground = Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        string badge = item.Kind switch
        {
            LibKind.Transition => item.SfxB != SfxKind.None ? Loc.T("layered sound") : item.Sfx != SfxKind.None ? Loc.T("with sound") : "Transition",
            LibKind.Sound => $"{item.Dur:0.##} s",
            LibKind.Look => "Look",
            LibKind.Graphic => "Title",
            _ => item.Kind.ToString(),
        };
        nameCol.Children.Add(new TextBlock { Text = badge, FontSize = 9, Foreground = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)) });
        nameBar.Child = nameCol;

        bool fav = LibFavs().Contains(item.Id);
        var star = new ToggleButton
        {
            Content = new TextBlock { Text = fav ? "\uE735" : "\uE734", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Foreground = Brushes.White },
            Width = 24, Height = 22, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 4, 4, 0), Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)),
            BorderThickness = new Thickness(0), Cursor = Cursors.Hand, IsChecked = fav, Opacity = fav ? 1 : 0,
            ToolTip = "Favorite",
        };
        star.Checked += (_, _) =>
        {
            LibFavs().Add(item.Id); SaveLibFavs();
            if (star.Content is TextBlock t) t.Text = "\uE735";
            star.Opacity = 1;
        };
        star.Unchecked += (_, _) =>
        {
            LibFavs().Remove(item.Id); SaveLibFavs();
            if (star.Content is TextBlock t) t.Text = "\uE734";
            if (!card.IsMouseOver) star.Opacity = 0;
            if (libraryPack == "Favorites") BuildEffectsList();
        };

        var root = new Grid();
        root.Children.Add(preview);
        root.Children.Add(nameBar);
        root.Children.Add(star);
        card.Child = root;

        bool hovering = false;
        card.MouseEnter += (_, _) =>
        {
            hovering = true;
            LibPreview.Bind(ed);
            preview.Source = LibPreview.Still(item);
            card.SetResourceReference(Border.BorderBrushProperty, "B.Accent");
            nameBar.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
            star.Opacity = 1;
            LibPreview.Animate(preview, item, () => hovering && card.IsMouseOver);
            StartProgramHover(item);
        };
        card.MouseLeave += (_, _) =>
        {
            hovering = false;
            card.SetResourceReference(Border.BorderBrushProperty, "B.Border");
            nameBar.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(100)));
            if (star.IsChecked != true) star.Opacity = 0;
            preview.Source = LibPreview.Still(item);
            StopProgramHover(item);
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
            if (e.OriginalSource is DependencyObject d && (d == star || IsDescendant(star, d as DependencyObject))) return;
            if (e.ClickCount == 2) { ApplyLibrary(item); e.Handled = true; return; }
            down = e.GetPosition(card);
        };
        card.PreviewMouseMove += (_, e) =>
        {
            if (down is not { } p0 || e.LeftButton != MouseButtonState.Pressed) { down = null; return; }
            if ((e.GetPosition(card) - p0).Length < 4) return;
            down = null;
            StopProgramHover(item);
            var data = new DataObject();
            data.SetData("CutPro.Library", item.Id);
            if (item.Kind == LibKind.Transition && item.TransKind != null) data.SetData("CutPro.Transition", item.TransKind);
            if (item.Kind == LibKind.Preset && item.Preset != null) data.SetData("CutPro.Preset", item.Preset);
            DragDrop.DoDragDrop(card, data, DragDropEffects.Copy);
        };
        return card;
    }

    static bool IsDescendant(DependencyObject root, DependencyObject? node)
    {
        while (node != null)
        {
            if (node == root) return true;
            node = VisualTreeHelper.GetParent(node);
        }
        return false;
    }

    // —— Program monitor hover sample (like MotionDuck / Premiere effect preview) ——
    Grid? libProgView;
    Image? libProgImg;
    TextBlock? libProgLabel;
    LibItem? libProgItem;
    bool libProgLive;

    void EnsureProgramHover()
    {
        if (libProgView != null) return;
        libProgView = new Grid
        {
            Background = Brushes.Black, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            Width = Editor.W, Height = Editor.H,
        };
        libProgImg = new Image { Stretch = Stretch.UniformToFill };
        libProgLabel = new TextBlock
        {
            Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(18, 0, 18, 18), Padding = new Thickness(10, 5, 10, 5),
            Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)),
        };
        var badge = new TextBlock
        {
            Text = "PREVIEW", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 14, 18, 0), Padding = new Thickness(8, 3, 8, 3),
            Background = new SolidColorBrush(Color.FromArgb(180, 90, 40, 160)),
        };
        libProgView.Children.Add(libProgImg);
        libProgView.Children.Add(libProgLabel);
        libProgView.Children.Add(badge);
        ((Grid)Pv.Parent).Children.Add(libProgView);
    }

    void StartProgramHover(LibItem item)
    {
        // Don't cover live playback — sample only while paused (Premiere-style)
        if (playing) return;
        EnsureProgramHover();
        LibPreview.Bind(ed);
        libProgItem = item;
        libProgLive = true;
        libProgView!.Width = Editor.W;
        libProgView.Height = Editor.H;
        libProgView.Visibility = Visibility.Visible;
        libProgLabel!.Text = item.Name + (string.IsNullOrEmpty(item.Help) ? "" : "  ·  " + item.Help);
        libProgImg!.Source = LibPreview.StillProgram(item);
        LibPreview.Animate(libProgImg, item, () =>
        {
            if (playing) { StopProgramHover(item); return false; }
            return libProgLive && libProgItem == item;
        }, Editor.W, Editor.H);
    }

    void StopProgramHover(LibItem? item = null)
    {
        if (item != null && libProgItem != null && libProgItem != item) return;
        libProgLive = false;
        libProgItem = null;
        if (libProgView != null) libProgView.Visibility = Visibility.Collapsed;
        if (libProgImg != null) libProgImg.Source = null;
    }
}
