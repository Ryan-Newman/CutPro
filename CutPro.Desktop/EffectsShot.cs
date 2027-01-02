using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;

namespace CutPro.Desktop;

static class EffectsShot
{
    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        Program.BuildHeadlessApp().SetupWithoutStarting();
        var clip = FindClip();
        if (clip == null) { Console.Error.WriteLine("short-portrait.mp4 missing"); return 1; }
        foreach (bool light in new[] { false, true })
        {
            string tag = light ? "light" : "dark";
            Shot(dir, clip, light, "avalonia-gallery-" + tag + ".png", view =>
            {
                view.SeedRecents("tr.dissolve", "tr.ink-bleed", "tr.wipe-left", "tr.dip-black");
                view.SelectFirst();
            });
            Shot(dir, clip, light, "avalonia-gallery-" + tag + "-hover.png", view =>
            {
                view.SeedRecents("tr.dissolve", "tr.ink-bleed", "tr.wipe-left", "tr.dip-black");
                view.SelectFirst();
                var second = CutPro.EffectLibrary.All.First(i => i.Category == "transition" && i.Id != view.FocusedItem?.Id);
                view.ShowHover(second.Id);
            });
            Shot(dir, clip, light, "avalonia-gallery-" + tag + "-titles.png", view =>
            {
                view.ShowCategory("title");
                view.SelectItem("ti.verse-lower");
            });
            Shot(dir, clip, light, "avalonia-gallery-" + tag + "-looks.png", view =>
            {
                view.ShowCategory("effect");
                view.SelectFirst();
            });
            Shot(dir, clip, light, "avalonia-gallery-" + tag + "-packs.png", view =>
            {
                view.ShowCategory("packs");
                view.SelectFirst();
            });
        }
        Shot(dir, null, false, "avalonia-gallery-dark-empty.png", view => view.SelectFirst());
        Console.WriteLine("wrote gallery shots to " + dir);
        return 0;
    }

    static void Shot(string dir, string? clip, bool light, string name, Action<EffectsGalleryView> setup)
    {
        var view = new EffectsGalleryView(light, clip);
        var win = new Window { Width = 1680, Height = 945, Content = view };
        win.Show();
        setup(view);
        view.WarmVisible(12);
        setup(view);
        win.CaptureRenderedFrame();
        var bmp = win.CaptureRenderedFrame();
        if (bmp == null) throw new InvalidOperationException("no frame");
        bmp.Save(Path.Combine(dir, name), PngBitmapEncoderOptions.Default);
        win.Close();
    }

    static string? FindClip()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null)
        {
            var p = Path.Combine(dir.FullName, "tests", "effects", "short-portrait.mp4");
            if (File.Exists(p)) return p;
            dir = dir.Parent;
        }
        return null;
    }
}
