using CutPro;

namespace CutPro.Mobile;

public sealed partial class RootPage
{
    string effectsCat = "transition";
    string effectsQuery = "";
    EffectDef? effectsFocus;
    readonly Dictionary<string, byte[]> effectPosters = new(StringComparer.Ordinal);

    View EffectsSheet()
    {
        var pal = ThemeService.Pal;
        var items = VisibleEffects().ToList();
        effectsFocus ??= items.FirstOrDefault();
        var box = new VerticalStackLayout { Spacing = 8, Padding = 14, BackgroundColor = ThemeService.C(pal.Surface) };
        box.Add(Handle());
        box.Add(RowBetween(Lbl("Effects", 17, 800, pal.Text), Lbl(items.Count + " free", 12, 600, pal.Text2)));

        var search = new Entry
        {
            Placeholder = "Search effects",
            Text = effectsQuery,
            TextColor = ThemeService.C(pal.Text),
            PlaceholderColor = ThemeService.C(pal.Text2),
            BackgroundColor = ThemeService.C(pal.Raised),
        };
        search.TextChanged += (_, e) =>
        {
            string next = e.NewTextValue ?? "";
            if (next == effectsQuery) return;
            effectsQuery = next;
            Rebuild();
        };
        box.Add(search);

        var cats = new HorizontalStackLayout { Spacing = 6 };
        foreach (var (id, label) in new[] { ("transition", "Transitions"), ("title", "Titles"), ("effect", "Looks"), ("overlay", "Overlays") })
        {
            bool on = effectsCat == id;
            var chip = new Border
            {
                Padding = new Thickness(10, 6),
                BackgroundColor = ThemeService.C(on ? pal.Gold : pal.Raised),
                Stroke = ThemeService.C(on ? pal.Gold : pal.Border),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                Content = Lbl(label, 12, on ? 750 : 550, on ? pal.OnGold : pal.Text),
            };
            string pick = id;
            BindTap(chip, () => { effectsCat = pick; effectsFocus = null; Rebuild(); });
            cats.Add(chip);
        }
        box.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = cats });

        var grid = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        int shown = 0;
        foreach (var item in items.Take(12))
        {
            var card = EffectCard(item, pal);
            grid.Add(card, shown % 2, shown / 2);
            shown++;
        }
        for (int r = 0; r < (shown + 1) / 2; r++)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        box.Add(new ScrollView { Content = grid, HeightRequest = 280 });

        if (!HasUserClip())
            box.Add(Lbl(EffectPlaceholder.Hint, 12, 600, pal.GoldText));
        if (effectsFocus != null)
        {
            box.Add(Lbl(effectsFocus.Name, 15, 750, pal.Text));
            box.Add(Lbl(KindHeading(effectsFocus.Category), 12, 700, pal.GoldText));
            foreach (var param in effectsFocus.Params.Take(3))
            {
                double val = param.DefaultNumber();
                bool seconds = param.Unit == "s" || param.Label.Contains("Duration");
                box.Add(Lbl(param.Label + "  " + (seconds ? val.ToString("0.0") + " s" : val.ToString("0.##")), 12, 500, pal.Text2));
            }
            box.Add(GoldBtn("Apply", () => ApplyMobileEffect(effectsFocus)));
        }
        box.Add(GhostBtn("Done", () => { Vm.SheetOpen = false; Vm.Go(AppScreen.Editor); }));
        _ = FillEffectPosters(items.Take(12).ToList());
        return box;
    }

    View EffectCard(EffectDef item, Palette pal)
    {
        bool on = effectsFocus?.Id == item.Id;
        var art = new Image { HeightRequest = 84, Aspect = Aspect.AspectFill, BackgroundColor = Colors.Black };
        if (effectPosters.TryGetValue(item.Id, out var png))
            art.Source = ImageSource.FromStream(() => new MemoryStream(png));
        var stack = new VerticalStackLayout { Spacing = 4 };
        stack.Add(new Border
        {
            Stroke = ThemeService.C(on ? pal.Gold : pal.Border),
            StrokeThickness = on ? 2 : 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Content = art,
        });
        stack.Add(Lbl(item.Name, 12, 650, pal.Text));
        BindTap(stack, () => { effectsFocus = item; Rebuild(); });
        return stack;
    }

    async Task FillEffectPosters(List<EffectDef> items)
    {
        string? clip = UserClipPath();
        bool changed = false;
        foreach (var item in items)
        {
            if (effectPosters.ContainsKey(item.Id)) continue;
            try
            {
                var png = clip == null
                    ? await MobileEffectPreview.PlaceholderPngAsync(item, 1.0, 320)
                    : await MobileEffectPreview.PngAsync(item, clip, 1.0, 320);
                if (png == null) continue;
                effectPosters[item.Id] = png;
                changed = true;
            }
            catch { }
        }
        if (changed) MainThread.BeginInvokeOnMainThread(Rebuild);
    }

    bool HasUserClip() => UserClipPath() != null;

    string? UserClipPath()
    {
        foreach (var media in Vm.Project.Media)
        {
            if (!File.Exists(media.Path) || SampleMedia.IsSample(media.Path)) continue;
            return media.Path;
        }
        return null;
    }

    void ApplyMobileEffect(EffectDef item)
    {
        Vm.Edit(p =>
        {
            p.AppliedEffectId = item.Id;
            if (item.Category is "title" or "caption-style" or "text-animation")
            {
                p.Titles.Add(new MobileTitle
                {
                    Text = item.SampleText?.FirstOrDefault() ?? item.Name,
                    Start = Vm.Time,
                    Duration = item.DurationDefault ?? 3,
                    Role = item.Category == "title" ? "caption" : "title",
                });
            }
        });
        Vm.SheetOpen = false;
        Vm.Go(AppScreen.Editor);
    }

    IEnumerable<EffectDef> VisibleEffects()
    {
        IEnumerable<EffectDef> items = EffectLibrary.MobileM1;
        items = effectsCat switch
        {
            "title" => items.Where(i => i.Category is "title" or "text-animation" or "caption-style"),
            "effect" => items.Where(i => i.Category is "effect" or "color-look"),
            "overlay" => items.Where(i => i.Category is "overlay" or "sticker"),
            _ => items.Where(i => i.Category == "transition"),
        };
        if (!string.IsNullOrWhiteSpace(effectsQuery))
            items = items.Where(i => i.Name.Contains(effectsQuery, StringComparison.OrdinalIgnoreCase));
        return items;
    }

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
        _ => "Effect",
    };
}
