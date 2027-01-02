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
        foreach (bool light in new[] { false, true })
        {
            var view = new EffectsGalleryView(light, clip);
            var win = new Window { Width = 1280, Height = 800, Content = view };
            win.Show();
            view.WarmPreviews(12);
            var bmp = win.CaptureRenderedFrame();
            if (bmp == null) return 1;
            bmp.Save(Path.Combine(dir, light ? "avalonia-gallery-light.png" : "avalonia-gallery-dark.png"), PngBitmapEncoderOptions.Default);
            win.Close();
        }
        Console.WriteLine("wrote gallery shots to " + dir);
        return 0;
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
