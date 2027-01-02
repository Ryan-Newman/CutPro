using CutPro;

namespace CutPro.Mobile;

public sealed partial class RootPage
{
    View BuildOnboarding()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(Lbl("Choose a look", 26, 800, pal.Text));
        stack.Add(Lbl("Clip Feed 2.0 is selected. You can change this later in Me.", 15, 400, pal.Text2));
        stack.Add(ChoiceCard("Clip Feed 2.0", "Find Shorts, edit by words, post from the phone.", "spark", Vm.Layout == MobileLayoutKind.ClipFeed, () => Vm.SetLayout(MobileLayoutKind.ClipFeed)));
        stack.Add(ChoiceCard("Studio Bar", "Project hub and a layered editor.", "layers", Vm.Layout == MobileLayoutKind.StudioBar, () => Vm.SetLayout(MobileLayoutKind.StudioBar)));
        stack.Add(ChoiceCard("Gold Glass", "Footage fills the screen. Controls float.", "film", Vm.Layout == MobileLayoutKind.GoldGlass, () => Vm.SetLayout(MobileLayoutKind.GoldGlass)));
        stack.Add(ToggleRow("Light mode", Vm.Mode == ThemeMode.Light, v => Vm.SetMode(v ? ThemeMode.Light : ThemeMode.Dark)));
        stack.Add(GoldBtn("Continue", () => { Vm.Store.FirstRunDone = true; Rebuild(); }));
        return Scroll(stack);
    }

    View BuildHome() => Vm.Layout switch
    {
        MobileLayoutKind.StudioBar => HomeA(),
        MobileLayoutKind.GoldGlass => HomeC(),
        _ => HomeB(),
    };

    View HomeB()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        var avatar = new Border
        {
            WidthRequest = 44, HeightRequest = 44,
            BackgroundColor = ThemeService.C(pal.Raised),
            Stroke = ThemeService.C(pal.Border),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 22 },
            Content = Lbl("RN", 13, 800, pal.Text),
        };
        ((Label)avatar.Content).HorizontalTextAlignment = TextAlignment.Center;
        ((Label)avatar.Content).VerticalTextAlignment = TextAlignment.Center;
        stack.Add(TopBar(Wordmark(), null, new HorizontalStackLayout { Spacing = 8, Children = { IconBtn("search", () => Vm.Go(AppScreen.Search)), avatar } }));
        var newest = Vm.Library.FirstOrDefault(HasRealVideo) ?? Vm.Library.FirstOrDefault() ?? Vm.Project;
        var card = new VerticalStackLayout { Spacing = 8 };
        if (!Vm.SampleLibrary && !HasRealVideo(newest))
        {
            card.Add(Lbl("UPLOAD A VIDEO", 11, 800, pal.GoldText));
            card.Add(Lbl("Choose a sermon or long video from your library.", 15, 500, pal.Text));
            card.Add(GoldBtn("Upload a video", async () => await ImportFromLibrary()));
            var emptyLinks = new HorizontalStackLayout { Spacing = 18, HorizontalOptions = LayoutOptions.Center };
            emptyLinks.Add(Link("Files", async () => await ImportFromFiles()));
            emptyLinks.Add(Link("Paste a link", () => Vm.Go(AppScreen.Search)));
            emptyLinks.Add(Link("Try a sample", () => { Vm.SeedSampleLibrary(); Rebuild(); }));
            card.Add(emptyLinks);
        }
        else
        {
            var newestLabel = Lbl("NEWEST LONG VIDEO", 11, 800, pal.GoldText);
            newestLabel.Margin = new Thickness(0, 2, 0, 0);
            card.Add(newestLabel);
            double heroH = Compact ? 72 : 116;
            var shot = new Grid { HeightRequest = heroH };
            shot.Add(Thumb(0, -1, heroH, newest.CoverThumb ?? newest.Media.FirstOrDefault()?.ThumbnailPath));
            var badge = Lbl(Fmt(newest.Media.FirstOrDefault()?.Duration ?? newest.Duration), 11, 700, DesignTokens.VideoWhite);
            badge.HorizontalOptions = LayoutOptions.End;
            badge.VerticalOptions = LayoutOptions.End;
            badge.Margin = 8;
            shot.Add(badge);
            card.Add(shot);
            card.Add(Lbl(newest.Name, 15, 800, pal.Text));
            card.Add(Lbl("Camera roll", 13, 500, pal.Text2));
            card.Add(GoldBtn("Find Shorts", () => { Vm.Project = newest; Vm.Go(AppScreen.ClipSetup); }));
            var links = new HorizontalStackLayout { Spacing = 18, HorizontalOptions = LayoutOptions.Center };
            links.Add(Link("Other video", async () => await ImportFromLibrary()));
            links.Add(Link("Paste a link", () => Vm.Go(AppScreen.Search)));
            card.Add(links);
        }
        stack.Add(Card(card));
        var queue = Vm.Library.Skip(1).FirstOrDefault();
        if (queue != null)
        {
            var q = new Grid { ColumnDefinitions = { AutoCol(), Star(), AutoCol() }, ColumnSpacing = 10, Padding = 10 };
            q.Add(Ring(0.62, 32, "62%"), 0);
            var qt = new VerticalStackLayout { Children = { Lbl(queue.Name, 13, 700, pal.Text), Lbl("Finding moments · 3 found so far", 11, 500, pal.Text2) } };
            q.Add(qt, 1);
            q.Add(Icon("chevR", pal.Text2, 16), 2);
            BindTap(q, () => { Vm.Project = queue; Vm.Go(AppScreen.Processing); });
            stack.Add(Card(q));
        }
        stack.Add(RowBetween(Lbl("Ready to post", 15, 800, pal.Text), Link("All " + Vm.Project.Shorts.Count, () => { Vm.ClipsPushed = true; Vm.ShowGrid = false; Vm.Go(AppScreen.Results); })));
        var strip = new HorizontalStackLayout { Spacing = 8 };
        int i = 0;
        foreach (var s in Vm.Project.Shorts.Take(6))
        {
            int k = i++;
            double stripH = Compact ? 64 : 112;
            var cell = new Grid { WidthRequest = 70, HeightRequest = stripH };
            cell.Add(Thumb(k, 70, stripH, s.ThumbnailPath));
            var ring = Ring(s.Score / 100.0, 22, s.Score.ToString(), onVideo: true);
            ring.HorizontalOptions = LayoutOptions.Start;
            ring.VerticalOptions = LayoutOptions.Start;
            ring.Margin = 4;
            cell.Add(ring);
            var idx = k;
            BindTap(cell, () => { Vm.FeedIndex = idx; Vm.ShowGrid = false; Vm.Go(AppScreen.Results); });
            strip.Add(cell);
        }
        stack.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = strip });
        var home = Scroll(stack);
        home.Padding = new Thickness(0, 0, 0, Compact ? 28 : 12);
        return home;
    }

    View HomeA()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(Lbl("Projects", 28, 800, pal.Text), null, new HorizontalStackLayout { Spacing = 8, Children = { IconBtn("search", () => Vm.Go(AppScreen.Search)), IconBtn("gear", () => Vm.Go(AppScreen.Settings)) } }));
        stack.Add(GoldBtn("Upload a video", async () => await ImportFromLibrary()));
        if (Vm.Library.Count == 0)
            stack.Add(Link("Try a sample", () => { Vm.SeedSampleLibrary(); Rebuild(); }));
        var tools = new Grid { ColumnDefinitions = { Star(), Star(), Star(), Star() }, ColumnSpacing = 6 };
        string[][] qt = { new[] { "spark", "Auto Clip" }, new[] { "cc", "Captions" }, new[] { "wand", "Clean speech" }, new[] { "crop", "Reframe" } };
        for (int i = 0; i < 4; i++)
        {
            int k = i;
            var tile = new Border
            {
                Padding = 8,
                MinimumHeightRequest = 64,
                BackgroundColor = ThemeService.C(pal.Raised),
                Stroke = ThemeService.C(pal.Border),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = (float)DesignTokens.RadiusControl(Vm.Layout) },
                Content = new VerticalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.Center, Children = { Icon(qt[i][0], pal.GoldText, 18), Lbl(qt[i][1], 11, 650, pal.Text) } },
            };
            BindTap(tile, () =>
            {
                if (k == 0) Vm.Go(AppScreen.ClipSetup);
                else if (k == 1) Vm.Go(AppScreen.Captions);
                else if (k == 2) _ = CleanSpeech();
                else _ = Reframe();
            });
            tools.Add(tile, i, 0);
        }
        stack.Add(tools);
        stack.Add(RowBetween(Lbl("Recent", 17, 750, pal.Text), Lbl("Last edited", 13, 500, pal.Text2)));
        var grid = new Grid { ColumnDefinitions = { Star(), Star() }, ColumnSpacing = 10, RowSpacing = 10 };
        int n = 0;
        foreach (var p in Vm.Library)
        {
            if (n % 2 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.Add(ProjectTile(p, n), n % 2, n / 2);
            n++;
        }
        stack.Add(grid);
        return Scroll(stack);
    }

    View HomeC()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(Lbl("Projects", 34, 800, pal.Text), null, IconBtn("search", () => Vm.Go(AppScreen.Search))));
        stack.Add(Lbl($"{Vm.Library.Count} projects · {Vm.Project.Shorts.Count} Shorts ready", 13, 500, pal.Text2));
        if (!Vm.SampleLibrary && (Vm.Library.Count == 0 || !Vm.Library.Any(HasRealVideo)))
        {
            stack.Add(GoldBtn("Upload a video", async () => await ImportFromLibrary()));
            stack.Add(Link("Try a sample", () => { Vm.SeedSampleLibrary(); Rebuild(); }));
            return Scroll(stack);
        }
        var cont = Vm.Library.FirstOrDefault() ?? Vm.Project;
        var hero = new Grid { HeightRequest = 176 };
        hero.Add(Thumb(0, -1, 176, cont.Media.FirstOrDefault()?.ThumbnailPath));
        var meta = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.End,
            Padding = 12,
            Children =
            {
                Lbl("CONTINUE", 11, 800, DesignTokens.VideoWhite),
                Lbl(cont.Name, 17, 800, DesignTokens.VideoWhite),
                Lbl(cont.Shorts.Count == 0 ? "No Shorts yet" : cont.Shorts.Count + " Shorts · edited recently", 13, 500, DesignTokens.VideoWhite),
            }
        };
        hero.Add(meta);
        var resume = GoldPill("Resume", () => { Vm.Project = cont; Vm.Go(AppScreen.Editor); });
        resume.HorizontalOptions = LayoutOptions.End;
        resume.VerticalOptions = LayoutOptions.End;
        resume.Margin = 10;
        hero.Add(resume);
        BindTap(hero, () => { Vm.Project = cont; Vm.Go(AppScreen.Editor); });
        stack.Add(hero);
        stack.Add(RowBetween(Lbl("Start from a template", 17, 800, pal.Text), Link("See all", () => Vm.Go(AppScreen.Picker))));
        var temps = new HorizontalStackLayout { Spacing = 8 };
        foreach (var t in new[] { ("Sermon Short", "1 video · 30–60s", 1), ("Testimony", "1 video · captions", 2), ("Event recap", "3–8 clips · music", 3) })
        {
            var cell = new Grid { WidthRequest = 96, HeightRequest = 138 };
            cell.Add(Thumb(t.Item3, 96, 138));
            var cap = new VerticalStackLayout { VerticalOptions = LayoutOptions.End, Padding = 8, Children = { Lbl(t.Item1, 13, 800, DesignTokens.VideoWhite), Lbl(t.Item2, 11, 500, DesignTokens.VideoWhite) } };
            cell.Add(cap);
            string name = t.Item1;
            BindTap(cell, () => { Vm.Project.Template = name; Vm.Go(AppScreen.ClipSetup); });
            temps.Add(cell);
        }
        stack.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = temps });
        return Scroll(stack);
    }

    View BuildImport() => Vm.Layout switch
    {
        MobileLayoutKind.StudioBar => ImportA(),
        MobileLayoutKind.GoldGlass => ImportC(),
        _ => ImportB(),
    };

    View ImportB()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl("Auto Clip", 17, 750, pal.Text), new ContentView { WidthRequest = 16 }));
        var hero = new Grid { HeightRequest = 124 };
        hero.Add(Thumb(0, -1, 124, Vm.Project.Media.FirstOrDefault()?.ThumbnailPath));
        hero.Add(Lbl(Vm.Project.Name + " · " + Fmt(Vm.Project.Media.FirstOrDefault()?.Duration ?? Vm.Project.Duration), 11, 700, DesignTokens.VideoWhite));
        stack.Add(hero);
        stack.Add(RowBetween(Lbl("Use this part", 13, 750, pal.Text), Lbl($"{Timecode(Vm.RangeStart)} – {Timecode(Vm.RangeEnd)}", 13, 500, pal.Text2)));
        stack.Add(Filmstrip(8));
        stack.Add(Lbl("What should the clips be about?", 15, 800, pal.Text));
        var prompt = new Entry
        {
            Placeholder = "e.g. peace in the storm, Mark 4",
            Text = Vm.ClipPrompt,
            TextColor = ThemeService.C(pal.Text),
            PlaceholderColor = ThemeService.C(pal.Text2),
            BackgroundColor = ThemeService.C(pal.Surface),
            MinimumHeightRequest = 44,
        };
        prompt.TextChanged += (_, e) => UiGuard.Run(() => Vm.ClipPrompt = e.NewTextValue ?? "");
        prompt.Completed += (_, _) => _ = UiGuard.RunAsync(RunAutoClip);
        stack.Add(prompt);
        stack.Add(Chips(new[] { "Length · Auto", "Sermon", "Karaoke gold", "Face 9:16", "Cut fillers" }, 2, i =>
        {
            if (i == 0) Vm.ClipRequest.Length = Vm.ClipRequest.Length == "Auto" ? "30-60" : "Auto";
            if (i == 4) _ = CleanSpeech();
            Rebuild();
        }));
        stack.Add(GoldBtn("Find Shorts", async () => await RunAutoClip()));
        stack.Add(Lbl("On this phone · free · no watermark", 11, 500, pal.Text2));
        return Scroll(stack);
    }

    View ImportA()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(IconBtn("x", () => Vm.Go(AppScreen.Home)), Lbl("Add media", 17, 750, pal.Text), Link("Albums", () => Vm.Go(AppScreen.Picker))));
        stack.Add(Seg(new[] { "Videos", "Photos", "All" }, 0, _ => { }));
        stack.Add(Chips(new[] { "Long · 10 min+", "This week", "Faces" }, Vm.ResultFilter, i => { Vm.ResultFilter = i; Rebuild(); }));
        var grid = new Grid { ColumnDefinitions = { Star(), Star(), Star() }, ColumnSpacing = 2, RowSpacing = 2 };
        for (int i = 0; i < 9; i++)
        {
            if (i % 3 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var cell = new Grid { HeightRequest = 84 };
            cell.Add(Thumb(i, -1, 84));
            cell.Add(Lbl(i == 0 ? "48:12" : "0:48", 11, 700, DesignTokens.VideoWhite));
            grid.Add(cell, i % 3, i / 3);
        }
        stack.Add(grid);
        stack.Add(GoldBtn("Choose video", async () => await ImportFromLibrary()));
        return Scroll(stack);
    }

    View ImportC()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        string template = string.IsNullOrEmpty(Vm.Project.Template) ? "Sermon Short" : Vm.Project.Template;
        stack.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl(template, 17, 800, pal.Text), new ContentView { WidthRequest = 16 }));
        var example = new Grid { HeightRequest = 212, WidthRequest = 132, HorizontalOptions = LayoutOptions.Center };
        example.Add(Thumb(1, 132, 212));
        example.Add(Lbl("Example", 11, 750, DesignTokens.VideoWhite));
        stack.Add(example);
        var videoSlot = Slot("Long video", Vm.Project.Name + " · " + Fmt(Vm.Project.Media.FirstOrDefault()?.Duration ?? 0), HasRealVideo(Vm.Project));
        BindTap(videoSlot, () => _ = ImportFromLibrary());
        stack.Add(videoSlot);
        stack.Add(Slot("Church logo", "Optional · 1 photo", false));
        stack.Add(Slot("Music", "Soft piano · picked to fit", true));
        stack.Add(GoldBtn("Make my Shorts", async () => await RunAutoClip()));
        return Scroll(stack);
    }

    View Slot(string title, string detail, bool done)
    {
        var pal = ThemeService.Pal;
        var row = new Grid { ColumnDefinitions = { AutoCol(), Star() }, ColumnSpacing = 10, Padding = 8, MinimumHeightRequest = 44 };
        row.Add(Lbl(done ? "✓" : "2", 15, 800, done ? pal.GoldText : pal.Text2), 0);
        row.Add(new VerticalStackLayout { Children = { Lbl(title, 13, 700, pal.Text), Lbl(detail, 11, 400, pal.Text2) } }, 1);
        return Card(row);
    }

    static bool HasRealVideo(MobileProject project) =>
        project.Media.Any(m => m.Kind == MobileMediaKind.Video && !string.IsNullOrWhiteSpace(m.Path) && File.Exists(m.Path) && !SampleMedia.IsSample(m.Path));

    View BuildResults()
    {
        if (Vm.CurrentShort() == null) return EmptyShorts();
        return Vm.Layout switch
        {
            MobileLayoutKind.StudioBar => ResultsA(),
            MobileLayoutKind.GoldGlass => ResultsC(),
            _ => Vm.ShowGrid ? ResultsA() : FeedB(),
        };
    }

    View EmptyShorts()
    {
        var pal = ThemeService.Pal;
        bool pushed = Vm.ClipsPushed;
        var page = new Grid
        {
            RowDefinitions = { Auto(), StarRow() },
            Padding = DesignTokens.ScreenMargin(Vm.Layout),
            BackgroundColor = ThemeService.C(pal.Bg),
        };
        View leading = pushed
            ? IconBtn("chevL", () => { Vm.ClipsPushed = false; Vm.Go(AppScreen.Home); })
            : new ContentView { WidthRequest = 44, HeightRequest = 44 };
        var title = Lbl("Clips", Vm.Layout == MobileLayoutKind.StudioBar ? 17 : 20, 750, pal.Text);
        page.Add(TopBar(leading, title, new ContentView { WidthRequest = 44 }), 0, 0);

        string glyph = Vm.Layout == MobileLayoutKind.ClipFeed ? "spark" : "film";
        var mark = new Border
        {
            WidthRequest = 72,
            HeightRequest = 72,
            Stroke = ThemeService.C(pal.Gold),
            StrokeThickness = Vm.Layout == MobileLayoutKind.StudioBar ? 1.5 : 2,
            BackgroundColor = ThemeService.C(pal.Gold).WithAlpha(Vm.Layout == MobileLayoutKind.GoldGlass ? 0.16f : 0.12f),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 36 },
            HorizontalOptions = LayoutOptions.Center,
            Content = Icon(glyph, pal.GoldText, 28),
        };
        ((View)mark.Content).HorizontalOptions = LayoutOptions.Center;
        ((View)mark.Content).VerticalOptions = LayoutOptions.Center;

        var headline = Lbl("No Shorts yet", 26, 800, pal.Text);
        headline.HorizontalTextAlignment = TextAlignment.Center;
        var body = Lbl("Find moments in a long video. They show up here when they are ready.", 15, 400, pal.Text2);
        body.HorizontalTextAlignment = TextAlignment.Center;
        body.HorizontalOptions = LayoutOptions.Center;
        body.MaximumWidthRequest = 280;

        var find = GoldBtn("Find Shorts", () => Vm.Go(AppScreen.ClipSetup));
        find.MaximumWidthRequest = 320;
        find.HorizontalOptions = LayoutOptions.Center;
        find.WidthRequest = 320;
        var import = Link("Import a video", () => _ = ImportFromLibrary());
        import.HorizontalOptions = LayoutOptions.Center;

        var block = new VerticalStackLayout
        {
            Spacing = 12,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Children = { mark, headline, body, find, import },
        };
        View content = block;
        if (Vm.Layout == MobileLayoutKind.GoldGlass)
        {
            content = new Border
            {
                Padding = new Thickness(22, 26),
                MaximumWidthRequest = 340,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                BackgroundColor = ThemeService.Store.ReduceTransparency ? ThemeService.C(pal.Surface) : ThemeService.C(pal.Surface).WithAlpha(0.72f),
                Stroke = ThemeService.C(pal.Border),
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = (float)DesignTokens.RadiusCard(Vm.Layout) },
                Content = block,
            };
        }
        page.Add(content, 0, 1);
        SemanticProperties.SetDescription(page, "No Shorts yet");
        return page;
    }

    IEnumerable<MobileShort> FilteredShorts()
    {
        IEnumerable<MobileShort> q = Vm.Project.Shorts;
        if (Vm.ResultFilter == 1) q = q.Where(s => s.Liked);
        if (Vm.ResultFilter == 2) q = q.Where(s => s.Duration < 60);
        if (Vm.ResultFilter == 3) q = q.OrderBy(s => s.Start);
        else q = q.OrderByDescending(s => s.Score);
        return q;
    }

    View ResultsA()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl(Vm.Project.Name, 17, 750, pal.Text), Link("Select", () => { })));
        stack.Add(Lbl(Vm.Project.Shorts.Count + " Shorts · best first", 13, 500, pal.Text2));
        stack.Add(Chips(new[] { "Score", "Liked", "Under 60s", "In order" }, Vm.ResultFilter, i => { Vm.ResultFilter = i; Rebuild(); }));
        var grid = new Grid { ColumnDefinitions = { Star(), Star() }, ColumnSpacing = 8, RowSpacing = 8 };
        int n = 0;
        foreach (var s in FilteredShorts())
        {
            if (n % 2 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var card = ShortCard(s, n);
            grid.Add(card, n % 2, n / 2);
            n++;
        }
        stack.Add(grid);
        int liked = Vm.Project.Shorts.Count(s => s.Liked);
        var actions = new Grid { ColumnDefinitions = { Star(), Star() }, ColumnSpacing = 8, Padding = new Thickness(16, 8, 16, 16), BackgroundColor = ThemeService.C(pal.Surface) };
        actions.Add(GhostBtn("Post " + liked, () => Vm.Go(AppScreen.Export)), 0);
        actions.Add(GoldBtn("Export " + liked, () => Vm.Go(AppScreen.Export)), 1);
        var page = new Grid { RowDefinitions = { StarRow(), Auto() }, BackgroundColor = ThemeService.C(pal.Bg) };
        page.Add(Scroll(stack), 0, 0);
        page.Add(actions, 0, 1);
        return page;
    }

    View ShortCard(MobileShort s, int k)
    {
        var pal = ThemeService.Pal;
        var frame = new Grid { HeightRequest = 156 };
        frame.Add(Thumb(k, -1, 156, s.ThumbnailPath));
        var ring = Ring(s.Score / 100.0, 28, s.Score.ToString(), onVideo: true);
        ring.Margin = 6;
        ring.HorizontalOptions = LayoutOptions.Start;
        ring.VerticalOptions = LayoutOptions.Start;
        frame.Add(ring);
        var stack = new VerticalStackLayout { Spacing = 4, Children = { frame, Lbl(s.Title, 13, 700, pal.Text) } };
        ((Label)stack.Children[1]).MaxLines = 2;
        BindTap(stack, () => OpenShort(s));
        SemanticProperties.SetDescription(stack, $"Score {s.Score}: Hook {DesignTokens.Grade(s.Hook)}, Flow {DesignTokens.Grade(s.Flow)}, Value {DesignTokens.Grade(s.Value)}");
        return stack;
    }

    View FeedB()
    {
        var s = Vm.CurrentShort();
        if (s == null) return EmptyShorts();
        var g = new Grid { BackgroundColor = ThemeService.C(ThemeService.Pal.Bg) };
        g.Add(new Image
        {
            Source = FrameLibrary.Poster(Vm.FeedIndex, s.ThumbnailPath ?? Vm.Project.Media.FirstOrDefault()?.ThumbnailPath, FrameLibrary.UsesSampleArt(Vm.Project)),
            Aspect = Aspect.AspectFill,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
        });
        var bars = new Grid { ColumnSpacing = 3, Margin = new Thickness(12, 8, 12, 0), VerticalOptions = LayoutOptions.Start, HeightRequest = 4 };
        int count = Math.Max(1, Vm.Project.Shorts.Count);
        for (int i = 0; i < count; i++)
        {
            bars.ColumnDefinitions.Add(Star());
            bars.Add(new BoxView { HeightRequest = 3, Color = i == Vm.FeedIndex ? ThemeService.C(DesignTokens.VideoGold) : Color.FromRgba(255, 255, 255, 90), CornerRadius = 2 }, i);
        }
        g.Add(bars);
        var top = TopBar(
            IconBtn("chevL", () => Vm.Go(AppScreen.Home), DesignTokens.VideoWhite),
            Lbl($"{Vm.FeedIndex + 1} of {Vm.Project.Shorts.Count}", 13, 750, DesignTokens.VideoWhite),
            IconBtn("grid", () => { Vm.ShowGrid = true; Rebuild(); }, DesignTokens.VideoWhite));
        top.VerticalOptions = LayoutOptions.Start;
        top.Margin = new Thickness(8, 16, 8, 0);
        g.Add(top);
        double feedTime = Math.Min(Vm.Project.Duration, 0.4 + Vm.FeedIndex * 0.35);
        var caption = Karaoke(PreviewHost.CaptionLine(Vm.Project, feedTime), 17);
        g.Add(caption);
        g.SizeChanged += (_, _) =>
        {
            if (g.Height > 1) caption.Margin = new Thickness(16, g.Height * 0.42, 56, 0);
        };
        var actions = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.End,
            HorizontalOptions = LayoutOptions.End,
            Margin = new Thickness(8, 72, 10, Compact ? 196 : 168),
            Spacing = 12,
            Children =
            {
                FeedAct("heart", "Like", s.Liked, () => { Vm.LikeCurrent(); Haptics.Play(HapticKind.Like); }),
                FeedAct("pencil", "Edit", false, () => { OpenShort(s); }),
                FeedAct("cc", "Style", false, () => Vm.Go(AppScreen.Captions)),
                FeedAct("x", "Skip", false, () => { Vm.SkipCurrent(); Haptics.Play(HapticKind.Soft); }),
            }
        };
        g.Add(actions);
        feedTitle = Lbl(s.Title, 17, 800, DesignTokens.VideoWhite);
        feedTitle.MaxLines = 2;
        feedTitle.LineBreakMode = LineBreakMode.TailTruncation;
        feedMeta = Lbl($"{Fmt(s.Duration)} · from {Timecode(s.Start)}", 11, 600, DesignTokens.VideoWhite);
        var bottom = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.End,
            Padding = new Thickness(14, 24, 78, 78),
            Children =
            {
                TitleRow(s),
                Chips(new[] { "Hook " + DesignTokens.Grade(s.Hook), "Flow " + DesignTokens.Grade(s.Flow), "Value " + DesignTokens.Grade(s.Value) }, -1, onVideo: true),
                Lbl(s.Reason, 13, 400, DesignTokens.VideoWhite),
            }
        };
        g.Add(bottom);
        var post = GoldBtn("Post this Short", () => Vm.Go(AppScreen.Export));
        post.VerticalOptions = LayoutOptions.End;
        post.Margin = new Thickness(14, 0, 14, 18);
        g.Add(post);
        var swipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Up };
        swipe.Swiped += (_, _) => UiGuard.Run(() =>
        {
            if (Vm.FeedIndex < Vm.Project.Shorts.Count - 1) { Vm.FeedIndex++; Haptics.Play(HapticKind.Selection); Rebuild(); }
        });
        g.GestureRecognizers.Add(swipe);
        SemanticProperties.SetDescription(g, $"Score {s.Score}: Hook {DesignTokens.Grade(s.Hook)}, Flow {DesignTokens.Grade(s.Flow)}, Value {DesignTokens.Grade(s.Value)}");
        return g;
    }

    View ResultsC()
    {
        var pal = ThemeService.Pal;
        var s = Vm.CurrentShort();
        if (s == null) return EmptyShorts();
        var stack = Col(pal);
        stack.Add(RowBetween(Lbl(Vm.Project.Shorts.Count + " Shorts", 28, 800, pal.Text), Link("Best first", () => { Vm.ResultFilter = 0; Rebuild(); })));
        var stage = new Grid { HeightRequest = Compact ? 260 : 300 };
        var sideL = Thumb(Math.Max(0, Vm.FeedIndex - 1), 110, 200);
        sideL.HorizontalOptions = LayoutOptions.Start;
        sideL.Opacity = 0.45;
        var sideR = Thumb(Vm.FeedIndex + 1, 110, 200);
        sideR.HorizontalOptions = LayoutOptions.End;
        sideR.Opacity = 0.45;
        var main = new Grid { WidthRequest = 168, HeightRequest = 280, HorizontalOptions = LayoutOptions.Center };
        main.Add(Thumb(Vm.FeedIndex, 168, 280, s.ThumbnailPath));
        var ring = Ring(s.Score / 100.0, 38, s.Score.ToString(), onVideo: true);
        ring.HorizontalOptions = LayoutOptions.End;
        ring.VerticalOptions = LayoutOptions.Start;
        ring.Margin = 8;
        main.Add(ring);
        stage.Add(sideL);
        stage.Add(sideR);
        stage.Add(main);
        stack.Add(stage);
        stack.Add(Lbl(s.Title, 17, 800, pal.Text));
        stack.Add(Lbl($"Hook {DesignTokens.Grade(s.Hook)} · Flow {DesignTokens.Grade(s.Flow)} · Value {DesignTokens.Grade(s.Value)} · from {Timecode(s.Start)}", 13, 500, pal.Text2));
        var bar = new HorizontalStackLayout { Spacing = 12, HorizontalOptions = LayoutOptions.Center, Padding = 8 };
        bar.Add(RoundAct("x", () => { Vm.SkipCurrent(); Rebuild(); }));
        bar.Add(RoundAct("heart", () => { Vm.LikeCurrent(); Rebuild(); }));
        bar.Add(RoundAct("pencil", () => OpenShort(s)));
        bar.Add(RoundAct("send", () => Vm.Go(AppScreen.Export), gold: true));
        stack.Add(new Border
        {
            Stroke = ThemeService.C(pal.Border),
            StrokeThickness = 1,
            BackgroundColor = ThemeService.C(pal.Surface),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 999 },
            Content = bar,
            Margin = new Thickness(16, 8),
        });
        var swipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Left };
        swipe.Swiped += (_, _) => UiGuard.Run(() => { if (Vm.FeedIndex < Vm.Project.Shorts.Count - 1) { Vm.FeedIndex++; Rebuild(); } });
        stack.GestureRecognizers.Add(swipe);
        return Scroll(stack);
    }

    View RoundAct(string icon, Action click, bool gold = false)
    {
        var pal = ThemeService.Pal;
        var b = new Border
        {
            WidthRequest = 44, HeightRequest = 44,
            BackgroundColor = ThemeService.C(gold ? pal.Gold : pal.Raised),
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 22 },
            Content = Icon(icon, gold ? pal.OnGold : pal.Text, 19),
        };
        ((View)b.Content).HorizontalOptions = LayoutOptions.Center;
        ((View)b.Content).VerticalOptions = LayoutOptions.Center;
        BindTap(b, click);
        return b;
    }

    View FeedAct(string icon, string label, bool on, Action click)
    {
        var circle = new Border
        {
            WidthRequest = 44, HeightRequest = 44,
            BackgroundColor = Color.FromRgba(0, 0, 0, 0.42),
            Stroke = Color.FromRgba(255, 255, 255, 46),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 22 },
            Padding = 0,
        };
        var glyph = Icon(icon, on ? DesignTokens.VideoGold : DesignTokens.VideoWhite, 19);
        glyph.HorizontalOptions = LayoutOptions.Center;
        glyph.VerticalOptions = LayoutOptions.Center;
        circle.Content = glyph;
        var col = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 4, WidthRequest = 52, MinimumHeightRequest = 44 };
        col.Add(circle);
        col.Add(Lbl(label, 11, 650, DesignTokens.VideoWhite));
        BindTap(col, click);
        SemanticProperties.SetDescription(col, label);
        return col;
    }

    View BuildEditor()
    {
        if (Vm.TimelineMode || Vm.Layout == MobileLayoutKind.StudioBar) return BuildTimelineEditor();
        if (Vm.Layout == MobileLayoutKind.GoldGlass) return EditorC();
        return EditorB();
    }

    View EditorB()
    {
        var pal = ThemeService.Pal;
        preview.ShowTitle = false;
        preview.FillFrame = true;
        preview.HeightRequest = Compact ? 180 : 220;
        preview.Bind(Vm.Project, Vm.Time, Vm.Playing);
        var g = new Grid { RowDefinitions = { Auto(), Auto(), Auto(), StarRow(), Auto() }, BackgroundColor = ThemeService.C(pal.Bg) };
        g.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Results)), Lbl($"Clip {Vm.FeedIndex + 1} · {Fmt(Vm.Project.Duration)}", 15, 750, pal.Text), GoldPill("Post", () => Vm.Go(AppScreen.Export))), 0, 0);
        g.Add(preview, 0, 1);
        var strip = new VerticalStackLayout { Padding = new Thickness(14, 6), Spacing = 4, Children = { Filmstrip(), new WaveformView(FrameLibrary.PeaksOrEmpty(), ThemeService.C(pal.Text2), 16) } };
        g.Add(strip, 0, 2);
        g.Add(Transcript(), 0, 3);
        g.Add(WordRail(), 0, 4);
        return g;
    }

    View EditorC()
    {
        var pal = ThemeService.Pal;
        preview.ShowTitle = false;
        preview.FillFrame = true;
        preview.HorizontalOptions = LayoutOptions.Fill;
        preview.VerticalOptions = LayoutOptions.Fill;
        preview.Bind(Vm.Project, Vm.Time, Vm.Playing);
        var g = new Grid { BackgroundColor = Colors.Black };
        g.Add(preview);
        var top = TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Results), DesignTokens.VideoWhite), Lbl($"Clip {Vm.FeedIndex + 1} · {Fmt(Vm.Project.Duration)}", 13, 750, DesignTokens.VideoWhite), GoldPill("Export", () => Vm.Go(AppScreen.Export)));
        top.VerticalOptions = LayoutOptions.Start;
        top.Margin = 12;
        g.Add(top);
        var tools = new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 0, 150) };
        tools.Add(LinkChip("Split", Split));
        tools.Add(LinkChip("Speed", () => { }));
        tools.Add(LinkChip("Reframe", () => _ = Reframe()));
        tools.Add(LinkChip("Delete", DeleteSel));
        g.Add(tools);
        var glass = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.End,
            Margin = new Thickness(10, 0, 10, 78),
            Padding = 10,
            BackgroundColor = Color.FromRgba(20, 18, 14, 180),
            Children =
            {
                RowBetween(Lbl(Timecode(Vm.Time), 12, 700, DesignTokens.VideoWhite), IconBtn("play", () => { Vm.Playing = !Vm.Playing; preview.TogglePlay(); }, DesignTokens.VideoWhite)),
                Filmstrip(6),
                new WaveformView(FrameLibrary.PeaksOrEmpty(), Colors.White, 12),
            }
        };
        g.Add(glass);
        var rail = new HorizontalStackLayout { Spacing = 8, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.End, Margin = new Thickness(10, 0, 10, 16) };
        foreach (var t in new[] { ("scissors", "Trim"), ("cc", "Captions"), ("crop", "Reframe"), ("music", "Music"), ("bolt", "Effects"), ("more", "More") })
        {
            var col = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center, MinimumWidthRequest = 44 };
            col.Add(Icon(t.Item1, DesignTokens.VideoWhite, 16));
            col.Add(Lbl(t.Item2, 11, 650, DesignTokens.VideoWhite));
            string name = t.Item2;
            BindTap(col, () =>
            {
                if (name == "Captions") Vm.Go(AppScreen.Captions);
                else if (name == "Reframe") _ = Reframe();
                else if (name == "Trim") Split();
            });
            rail.Add(col);
        }
        g.Add(rail);
        return g;
    }

    View LinkChip(string text, Action click)
    {
        var b = new Border
        {
            Padding = new Thickness(10, 8),
            MinimumHeightRequest = 44,
            BackgroundColor = Color.FromRgba(20, 18, 14, 180),
            Stroke = Color.FromRgba(255, 255, 255, 40),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 999 },
            Content = Lbl(text, 12, 700, DesignTokens.VideoWhite),
        };
        BindTap(b, click);
        return b;
    }

    View BuildTimelineEditor()
    {
        var pal = ThemeService.Pal;
        preview.ShowTitle = true;
        preview.FillFrame = false;
        preview.HeightRequest = Compact ? 180 : 216;
        preview.Bind(Vm.Project, Vm.Time, Vm.Playing);
        timeline.Bind(Vm);
        timeline.HeightRequest = 168;
        var g = new Grid { RowDefinitions = { Auto(), Auto(), Auto(), StarRow(), Auto() }, BackgroundColor = ThemeService.C(pal.Bg) };
        var quality = Link(Vm.QualityLabel + " · " + Vm.ExportFps, () =>
        {
            Vm.ExportHeight = Vm.ExportHeight == 1080 ? 720 : Vm.ExportHeight == 720 ? 2160 : 1080;
            Rebuild();
        });
        g.Add(TopBar(IconBtn("x", () => { Vm.TimelineMode = false; Vm.Go(Vm.Layout == MobileLayoutKind.StudioBar ? AppScreen.Home : AppScreen.Editor); }), quality, GoldPill("Export", () => Vm.Go(AppScreen.Export))), 0, 0);
        g.Add(preview, 0, 1);
        g.Add(RowBetween(Lbl($"{Timecode(Vm.Time)} / {Timecode(Vm.Project.Duration)}", 12, 650, pal.Text), IconBtn("play", () => { Vm.Playing = !Vm.Playing; preview.TogglePlay(); })), 0, 2);
        var layers = new VerticalStackLayout { Spacing = 6, Padding = 8, BackgroundColor = ThemeService.C(pal.Surface) };
        layers.Add(Lbl("Video", 11, 600, pal.Text2));
        layers.Add(timeline);
        layers.Add(Lbl("Captions", 11, 600, pal.Text2));
        var caps = new HorizontalStackLayout { Spacing = 4 };
        foreach (var c in Vm.Project.Captions.Take(4))
            caps.Add(Lbl(c.Text, 11, 700, pal.GoldText));
        layers.Add(caps);
        layers.Add(Lbl("Titles", 11, 600, pal.Text2));
        foreach (var t in Vm.Project.Titles.Take(2))
            layers.Add(Lbl(t.Text, 11, 700, pal.Text));
        layers.Add(Lbl("Audio", 11, 600, pal.Text2));
        layers.Add(new WaveformView(FrameLibrary.PeaksOrEmpty(), ThemeService.C(pal.Success), 16));
        g.Add(new ScrollView { Content = layers }, 0, 3);
        g.Add(SelectionToolbar(), 0, 4);
        return g;
    }

    View SelectionToolbar()
    {
        var pal = ThemeService.Pal;
        bool selected = Vm.SelectedClipId != null;
        var tools = selected
            ? new[] { ("split", "Split"), ("speed", "Speed"), ("vol", "Volume"), ("crop", "Reframe"), ("wand", "Clean up"), ("trash", "Delete") }
            : new[] { ("scissors", "Trim"), ("cc", "Captions"), ("music", "Music"), ("type", "Text"), ("layers", "Timeline"), ("more", "More") };
        var g = new Grid { BackgroundColor = ThemeService.C(pal.Surface), Padding = new Thickness(4, 6, 4, 14) };
        for (int i = 0; i < tools.Length; i++) g.ColumnDefinitions.Add(Star());
        for (int i = 0; i < tools.Length; i++)
        {
            int k = i;
            var col = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center, MinimumHeightRequest = 44 };
            bool danger = tools[i].Item2 == "Delete";
            col.Add(Icon(tools[i].Item1, danger ? pal.Danger : pal.Text, 17));
            col.Add(Lbl(tools[i].Item2, 11, 600, danger ? pal.Danger : pal.Text));
            BindTap(col, () =>
            {
                string name = tools[k].Item2;
                if (name == "Split" || name == "Trim") Split();
                else if (name == "Delete") DeleteSel();
                else if (name == "Reframe") _ = Reframe();
                else if (name == "Clean up") _ = CleanSpeech();
                else if (name == "Captions") Vm.Go(AppScreen.Captions);
                else if (name == "Speed") { Vm.ExportFps = Vm.ExportFps == 30 ? 60 : 30; Rebuild(); }
            });
            SemanticProperties.SetDescription(col, tools[i].Item2);
            g.Add(col, i, 0);
        }
        return g;
    }

    View WordRail()
    {
        var pal = ThemeService.Pal;
        var items = new[] { ("type", "Words"), ("cc", "Captions"), ("crop", "Reframe"), ("music", "Music"), ("image", "B-roll"), ("layers", "Timeline") };
        var g = new Grid { BackgroundColor = ThemeService.C(pal.Surface), Padding = new Thickness(4, 6, 4, 14) };
        for (int i = 0; i < items.Length; i++) g.ColumnDefinitions.Add(Star());
        for (int i = 0; i < items.Length; i++)
        {
            int k = i;
            bool on = Vm.EditorTool == items[i].Item2;
            var col = new VerticalStackLayout { HorizontalOptions = LayoutOptions.Center, MinimumHeightRequest = 44 };
            col.Add(Icon(items[i].Item1, on ? pal.GoldText : pal.Text, 18));
            col.Add(Lbl(items[i].Item2, 11, on ? 750 : 550, on ? pal.GoldText : pal.Text));
            BindTap(col, () =>
            {
                Vm.EditorTool = items[k].Item2;
                if (items[k].Item2 == "Captions") Vm.Go(AppScreen.Captions);
                else if (items[k].Item2 == "Timeline") { Vm.TimelineMode = true; Vm.Go(AppScreen.Timeline); }
                else if (items[k].Item2 == "Reframe") _ = Reframe();
                else Rebuild();
            });
            g.Add(col, i, 0);
        }
        return g;
    }

    View Transcript()
    {
        var pal = ThemeService.Pal;
        var wrap = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Padding = new Thickness(12, 4, 12, 12) };
        if (Vm.Project.Words.Count == 0)
            wrap.Add(Lbl("No words yet", 15, 500, pal.Text2));
        foreach (var w in Vm.Project.Words)
        {
            bool active = Vm.Time >= w.Start && Vm.Time < w.End;
            var lab = Lbl(w.Text + " ", 15, active ? 750 : 450, w.Struck ? pal.Text2 : active ? pal.OnGold : pal.Text);
            if (w.Struck) lab.TextDecorations = TextDecorations.Strikethrough;
            if (active) lab.BackgroundColor = ThemeService.C(pal.Gold);
            var id = w.Id;
            BindTap(lab, () =>
            {
                Vm.Edit(p => MobileTranscript.Strike(p, id));
                Haptics.Play(HapticKind.WordsCut);
            });
            lab.MinimumHeightRequest = 44;
            SemanticProperties.SetDescription(lab, w.Struck ? "Restore " + w.Text : "Cut " + w.Text);
            wrap.Add(lab);
        }
        int fillers = Vm.Project.Words.Count(w => SpeechCleanup.IsFiller(w.Text) && !w.Struck);
        var chips = Chips(new[] { "Cut " + fillers + " fillers", "Snap to sentence" }, 0, i =>
        {
            if (i == 0) { Vm.Edit(p => MobileTranscript.RemoveFillers(p)); Haptics.Play(HapticKind.WordsCut); }
            else Vm.Time = MobileTranscript.SnapToSentence(Vm.Project, Vm.Time);
            Rebuild();
        });
        return new ScrollView { Content = new VerticalStackLayout { Padding = new Thickness(12, 8, 12, 0), Children = { Lbl("12:04 · Pastor", 11, 650, pal.Text2), wrap, chips } } };
    }

    View BuildSheet() => Vm.Sheet == AppScreen.Export ? ExportSheet() : CaptionsSheet();

    View CaptionsSheet()
    {
        var pal = ThemeService.Pal;
        var box = new VerticalStackLayout { Spacing = 8, Padding = 14, BackgroundColor = ThemeService.C(pal.Surface) };
        box.Add(Handle());
        string[] tabs = Vm.Layout == MobileLayoutKind.StudioBar
            ? new[] { "Style", "Words", "Animate", "Position" }
            : Vm.Layout == MobileLayoutKind.GoldGlass
                ? new[] { "Style", "Color", "Motion", "Place" }
                : new[] { "Presets", "Highlight", "Position", "Lines" };
        if (!tabs.Contains(Vm.CaptionTab)) Vm.CaptionTab = tabs[0];
        int on = Array.IndexOf(tabs, Vm.CaptionTab);
        box.Add(Seg(tabs, Math.Max(0, on), i => Vm.CaptionTab = tabs[i]));
        if (Vm.CaptionTab is "Presets" or "Style")
        {
            var car = new ScrollView { Orientation = ScrollOrientation.Horizontal };
            var row = new HorizontalStackLayout { Spacing = 8 };
            for (int i = 0; i < DesignTokens.CaptionPresets.Length; i++)
                row.Add(PresetTile(i));
            car.Content = row;
            box.Add(car);
        }
        else if (Vm.CaptionTab is "Highlight" or "Color")
        {
            var colors = new HorizontalStackLayout { Spacing = 8 };
            foreach (var hex in DesignTokens.HighlightColors)
            {
                var hit = new Border
                {
                    WidthRequest = 44, HeightRequest = 44,
                    StrokeThickness = Vm.Project.CaptionHighlight == hex ? 2 : 0,
                    Stroke = ThemeService.C(pal.Gold),
                    BackgroundColor = Colors.Transparent,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 22 },
                    Content = new BoxView { Color = ThemeService.C(hex), WidthRequest = 22, HeightRequest = 22, CornerRadius = 11, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center },
                };
                string pick = hex;
                BindTap(hit, () => { Vm.Project.CaptionHighlight = pick; Haptics.Play(HapticKind.Preset); Rebuild(); });
                SemanticProperties.SetDescription(hit, "Highlight " + hex);
                colors.Add(hit);
            }
            box.Add(colors);
        }
        else if (Vm.CaptionTab is "Position" or "Place")
        {
            box.Add(Chips(new[] { "Top", "Middle", "Bottom" }, 2, _ => { }));
        }
        else if (Vm.CaptionTab is "Lines" or "Words")
        {
            box.Add(Seg(new[] { "1", "2", "3" }, Vm.WordsOnScreen - 1, i => Vm.WordsOnScreen = i + 1));
        }
        else
        {
            box.Add(Lbl("Words pop as they are spoken.", 13, 500, pal.Text2));
        }
        box.Add(RowBetween(Lbl("Words on screen", 13, 500, pal.Text2), Seg(new[] { "1", "2", "3" }, Vm.WordsOnScreen - 1, i => Vm.WordsOnScreen = i + 1)));
        int shortCount = Vm.Project.Shorts.Count;
        box.Add(GoldBtn(shortCount == 0 ? "Apply captions" : "Apply to all " + shortCount + " Shorts", () => { Vm.SheetOpen = false; Vm.Go(AppScreen.Editor); }));
        box.Add(GhostBtn("Done", () => { Vm.SheetOpen = false; Vm.Go(AppScreen.Editor); }));
        return new Grid { VerticalOptions = LayoutOptions.End, Children = { box } };
    }

    View PresetTile(int i)
    {
        var pal = ThemeService.Pal;
        bool on = Vm.Project.CaptionPreset == DesignTokens.CaptionPresetIds[i];
        var tile = new Border
        {
            WidthRequest = 78,
            Padding = 4,
            Stroke = ThemeService.C(on ? pal.Gold : pal.Border),
            StrokeThickness = on ? 2 : 1,
            BackgroundColor = ThemeService.C(pal.Raised),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = (float)DesignTokens.RadiusClip(Vm.Layout) },
            Content = new VerticalStackLayout
            {
                Children =
                {
                    Thumb(i, 68, 72),
                    Lbl(DesignTokens.CaptionPresets[i], 11, on ? 750 : 500, on ? pal.Text : pal.Text2),
                }
            },
        };
        BindTap(tile, () => { Vm.Project.CaptionPreset = DesignTokens.CaptionPresetIds[i]; Haptics.Play(HapticKind.Preset); Rebuild(); });
        SemanticProperties.SetDescription(tile, DesignTokens.CaptionPresets[i] + (on ? ", selected" : ""));
        return tile;
    }

    View ExportSheet()
    {
        var pal = ThemeService.Pal;
        var box = new VerticalStackLayout { Spacing = 8, Padding = 14, BackgroundColor = ThemeService.C(pal.Surface) };
        box.Add(Handle());
        var s = Vm.CurrentShort();
        box.Add(Lbl(Vm.Layout == MobileLayoutKind.ClipFeed ? "Post this Short" : "Export", 19, 800, pal.Text));
        box.Add(Lbl($"{s?.Title ?? Vm.Project.Name} · {Fmt(s?.Duration ?? Vm.Project.Duration)} · {Vm.QualityLabel} · {BurnLine()}", 13, 400, pal.Text2));
        box.Add(Seg(new[] { "720p", "1080p", "4K" }, Vm.ExportHeight == 720 ? 0 : Vm.ExportHeight >= 2160 ? 2 : 1, i => Vm.ExportHeight = i == 0 ? 720 : i == 2 ? 2160 : 1080));
        box.Add(ToggleRow("Burn in captions and titles", Vm.Project.BurnCaptions, v => { Vm.Project.BurnCaptions = v; Rebuild(); }));
        var caption = new Editor
        {
            Placeholder = "Write a caption",
            Text = Vm.PostCaption,
            TextColor = ThemeService.C(pal.Text),
            PlaceholderColor = ThemeService.C(pal.Text2),
            BackgroundColor = ThemeService.C(pal.Raised),
            HeightRequest = 72,
            AutoSize = EditorAutoSizeOption.TextChanges,
        };
        caption.TextChanged += (_, e) => UiGuard.Run(() => Vm.PostCaption = e.NewTextValue ?? "");
        box.Add(caption);
        box.Add(Link("Suggest", () =>
        {
            Vm.PostCaption = (s?.Title ?? Vm.Project.Name) + " #sermon #faith";
            Rebuild();
        }));
        foreach (var id in MobilePublish.PlatformIds)
        {
            var account = MobileAccounts.Get(id);
            bool on = id switch { "youtube" => Vm.PostYouTube, "tiktok" => Vm.PostTikTok, "instagram" => Vm.PostInstagram, _ => Vm.PostFacebook };
            string detail = account.Connected ? account.UserName : "Connect";
            var row = RowBetween(new VerticalStackLayout { Children = { Lbl(MobilePublish.PlatformName(id), 13, 700, pal.Text), Lbl(detail, 11, 500, account.Connected ? pal.Text2 : pal.GoldText) } },
                account.Connected ? ToggleOnly(on, v => SetPost(id, v)) : Link("Connect", () => Vm.Go(AppScreen.Settings)));
            box.Add(row);
        }
        box.Add(Chips(new[] { "Now", "Sun, Jan 3 · 9:00 AM" }, Vm.SchedulePost ? 1 : 0, i => { Vm.SchedulePost = i == 1; Rebuild(); }));
        int n = (Vm.PostYouTube ? 1 : 0) + (Vm.PostTikTok ? 1 : 0) + (Vm.PostInstagram ? 1 : 0) + (Vm.PostFacebook ? 1 : 0);
        box.Add(GoldBtn(Vm.SchedulePost ? $"Schedule {n} posts" : n > 0 ? $"Export and post to {n}" : "Export", async () =>
        {
            await ExportNow();
            if (n > 0) await PostNow();
        }));
        box.Add(GhostBtn("Share", async () =>
        {
            Vm.LastExport ??= await session.ExportAsync(null);
            await Share.Default.RequestAsync(new ShareFileRequest { Title = "Share V-Edit video", File = new ShareFile(Vm.LastExport) });
        }));
        return new ScrollView { VerticalOptions = LayoutOptions.End, Content = box };
    }

    void SetPost(string id, bool on)
    {
        if (id == "youtube") Vm.PostYouTube = on;
        else if (id == "tiktok") Vm.PostTikTok = on;
        else if (id == "instagram") Vm.PostInstagram = on;
        else Vm.PostFacebook = on;
    }

    View ToggleOnly(bool on, Action<bool> set)
    {
        var sw = new Switch { IsToggled = on, OnColor = ThemeService.C(ThemeService.Pal.Gold) };
        sw.Toggled += (_, e) => UiGuard.Run(() => set(e.Value));
        return sw;
    }

    View BuildSettings()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl("Me", 17, 700, pal.Text), new ContentView { WidthRequest = 16 }));
        stack.Add(Lbl("Layout", 13, 700, pal.Text2));
        stack.Add(ChoiceCard("Clip Feed 2.0", "Default. Black and Gold.", "spark", Vm.Layout == MobileLayoutKind.ClipFeed, () => Vm.SetLayout(MobileLayoutKind.ClipFeed)));
        stack.Add(ChoiceCard("Studio Bar", "Layered editor and project hub.", "layers", Vm.Layout == MobileLayoutKind.StudioBar, () => Vm.SetLayout(MobileLayoutKind.StudioBar)));
        stack.Add(ChoiceCard("Gold Glass", "Full-bleed footage and floating controls.", "film", Vm.Layout == MobileLayoutKind.GoldGlass, () => Vm.SetLayout(MobileLayoutKind.GoldGlass)));
        stack.Add(ToggleRow("Light mode", Vm.Mode == ThemeMode.Light, v => Vm.SetMode(v ? ThemeMode.Light : ThemeMode.Dark)));
        stack.Add(ToggleRow("Reduce Motion", Vm.Store.ReduceMotion, v => { Vm.Store.ReduceMotion = v; Rebuild(); }));
        stack.Add(ToggleRow("Reduce Transparency", Vm.Store.ReduceTransparency, v => { Vm.Store.ReduceTransparency = v; Rebuild(); }));
        stack.Add(Lbl("Accounts", 13, 700, pal.Text2));
        foreach (var id in MobilePublish.PlatformIds)
        {
            var account = MobileAccounts.Get(id);
            stack.Add(Lbl(MobilePublish.PlatformName(id) + " · " + (account.Connected ? account.UserName : "Not connected"), 15, 600, pal.Text));
            var idBox = new Entry { Placeholder = "Client ID", Text = account.ClientId, TextColor = ThemeService.C(pal.Text), PlaceholderColor = ThemeService.C(pal.Text2), MinimumHeightRequest = 44 };
            var secret = new Entry { Placeholder = "Client secret", Text = account.ClientSecret, IsPassword = true, TextColor = ThemeService.C(pal.Text), PlaceholderColor = ThemeService.C(pal.Text2), MinimumHeightRequest = 44 };
            stack.Add(idBox);
            stack.Add(secret);
            string platform = id;
            stack.Add(GhostBtn("Connect " + MobilePublish.PlatformName(id), async () =>
            {
                try { await MobileAccounts.ConnectAsync(platform, idBox.Text ?? "", secret.Text ?? ""); Rebuild(); }
                catch (Exception ex) { await ShowError("Connect", ex); }
            }));
        }
        stack.Add(Lbl("V-Edit 0.2.3", 11, 500, pal.Text2));
        return Scroll(stack);
    }

    View BuildCalendar()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(Lbl("Calendar", 22, 800, pal.Text));
        var current = Vm.CurrentShort();
        if (current == null)
        {
            stack.Add(Lbl("No Shorts yet. Find Shorts before you schedule a post.", 15, 400, pal.Text));
            stack.Add(GoldBtn("Find Shorts", () => Vm.Go(AppScreen.ClipSetup)));
        }
        else
        {
            stack.Add(Lbl(Vm.SchedulePost ? "Sun, Jan 3 · 9:00 AM · " + current.Title : "No posts scheduled yet.", 15, 400, pal.Text));
            stack.Add(GoldBtn("Schedule this Short", () => { Vm.SchedulePost = true; Vm.Go(AppScreen.Export); }));
        }
        return Scroll(stack);
    }

    View BuildProjects()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(TopBar(IconBtn("chevL", () => Vm.Go(AppScreen.Home)), Lbl("Projects", 17, 700, pal.Text), new ContentView { WidthRequest = 16 }));
        int i = 0;
        foreach (var p in Vm.Library) stack.Add(ProjectTile(p, i++));
        return Scroll(stack);
    }

    View BuildSearch()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        var e = new Entry { Placeholder = "Search projects or paste a link", Text = Vm.Query, TextColor = ThemeService.C(pal.Text), PlaceholderColor = ThemeService.C(pal.Text2), MinimumHeightRequest = 44 };
        e.TextChanged += (_, a) => UiGuard.Run(() => Vm.Query = a.NewTextValue ?? "");
        e.Completed += (_, _) => UiGuard.Run(Rebuild);
        stack.Add(e);
        foreach (var p in Vm.FilteredLibrary())
        {
            var row = Lbl(p.Name, 15, 600, pal.Text);
            var proj = p;
            BindTap(row, () => { Vm.Project = proj; Vm.Go(AppScreen.ClipSetup); });
            row.MinimumHeightRequest = 44;
            stack.Add(row);
        }
        stack.Add(GhostBtn("Close", () => Vm.Go(AppScreen.Home)));
        return Scroll(stack);
    }

    View BuildProcessing()
    {
        var pal = ThemeService.Pal;
        var stack = Col(pal);
        stack.Add(Lbl("Finding Shorts", 22, 800, pal.Text));
        stack.Add(Ring(Vm.ClipProgress.Fraction, 72, $"{Vm.ClipProgress.Fraction * 100:0}%"));
        stack.Add(Lbl(Vm.ClipProgress.Found.Count + " found so far", 15, 500, pal.Text2));
        return Scroll(stack);
    }

    View ProjectTile(MobileProject p, int k)
    {
        var pal = ThemeService.Pal;
        var stack = new VerticalStackLayout { Spacing = 4 };
        stack.Add(Thumb(k, -1, 112, p.Media.FirstOrDefault()?.ThumbnailPath));
        var title = Lbl(p.Name, 13, 700, pal.Text);
        title.MaxLines = 1;
        title.LineBreakMode = LineBreakMode.TailTruncation;
        stack.Add(title);
        stack.Add(Lbl(Fmt(p.Media.FirstOrDefault()?.Duration ?? p.Duration) + " · " + p.Shorts.Count + " Shorts", 11, 500, pal.Text2));
        BindTap(stack, () => { Vm.Project = p; Vm.Go(AppScreen.Editor); });
        return stack;
    }

    View TitleRow(MobileShort s)
    {
        var row = new Grid { ColumnDefinitions = { AutoCol(), Star() }, ColumnSpacing = 8 };
        row.Add(Ring(s.Score / 100.0, 40, s.Score.ToString(), onVideo: true), 0, 0);
        row.Add(new VerticalStackLayout { Children = { feedTitle!, feedMeta! } }, 1, 0);
        return row;
    }

    Label Karaoke(string line, double size)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var label = new Label
        {
            FontFamily = DesignTokens.CaptionFont,
            FontSize = size,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalOptions = LayoutOptions.Start,
        };
        var formatted = new FormattedString();
        for (int i = 0; i < words.Length; i++)
        {
            formatted.Spans.Add(new Span
            {
                Text = words[i].ToUpperInvariant() + (i == words.Length - 1 ? "" : " "),
                TextColor = i == Math.Min(1, words.Length - 1) ? ThemeService.C(DesignTokens.VideoGold) : Colors.White,
                FontFamily = DesignTokens.CaptionFont,
                FontAttributes = FontAttributes.Bold,
                FontSize = size,
            });
        }
        label.FormattedText = formatted;
        return label;
    }

    View Card(View content) => new Border
    {
        Padding = 10,
        BackgroundColor = ThemeService.C(ThemeService.Pal.Surface),
        Stroke = ThemeService.C(ThemeService.Pal.Border),
        StrokeThickness = 1,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = (float)DesignTokens.RadiusCard(Vm.Layout) },
        Content = content,
    };
}
