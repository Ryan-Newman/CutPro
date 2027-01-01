using CutPro;

namespace CutPro.Mobile;

/// <summary>Exports a dark sample with a title and caption, then checks a frame for the burned-in pixels.</summary>
public static partial class ExportCheck
{
    public static bool Active =>
        Environment.GetEnvironmentVariable("VEDIT_EXPORT_CHECK") == "1"
        || Preferences.Default.Get("vedit.exportCheck", false)
        || LaunchFlag();

    static bool LaunchFlag()
    {
        try
        {
            foreach (var a in Environment.GetCommandLineArgs())
                if (a is "-VEDIT_EXPORT_CHECK" or "VEDIT_EXPORT_CHECK" or "VEDIT_EXPORT_CHECK=1") return true;
        }
        catch { }
        return false;
    }

    public static string OutDir => Path.Combine(FileSystem.AppDataDirectory, "export-check");

    public static async Task RunIfRequested()
    {
        if (!Active) return;
        Directory.CreateDirectory(OutDir);
        File.WriteAllText(Path.Combine(OutDir, "started.txt"), "started");
        string result = Path.Combine(OutDir, "result.txt");
        try
        {
            await SampleMedia.EnsureAsync();
            var project = new MobileProject { Name = "export-check", Vertical = true, BurnCaptions = true, Fps = 30 };
            var media = new MobileMedia
            {
                Name = "export-check.mp4",
                Path = SampleMedia.CheckPath,
                Kind = MobileMediaKind.Video,
                Duration = 3,
                Width = 540,
                Height = 960,
                HasAudio = true,
            };
            MobileTimeline.AddClip(project, media);
            MobileTimeline.AddTitle(project, "VEDIT TITLE", 0.2, 2.4);
            project.Captions.Add(new MobileCaption { Start = 0.3, End = 2.6, Text = "VEDIT CAPTION" });

            string output = Path.Combine(OutDir, "burned.mp4");
            await PlatformExport.ExportAsync(project, output, null);
            string frame = Path.Combine(OutDir, "frame.png");
            var pixels = await GrabFrameAsync(output, 1.0, frame);
            // Look where the mockup and editor preview place the overlays, not a shifted export position.
            double titleY = PeakBrightY(pixels.Rgba, pixels.Width, pixels.Height, 0.06, 0.28);
            double captionY = PeakBrightY(pixels.Rgba, pixels.Width, pixels.Height, 0.52, 0.76);
            bool title = titleY >= OverlayLayout.TitleTop - 0.03 && titleY <= OverlayLayout.TitleTop + 0.08;
            bool caption = captionY >= OverlayLayout.CaptionTop - 0.03 && captionY <= OverlayLayout.CaptionTop + 0.10;
            string line = title && caption
                ? $"PASS title={title} caption={caption} {pixels.Width}x{pixels.Height} titleY={titleY:0.000} captionY={captionY:0.000}"
                : $"FAIL title={title} caption={caption} {pixels.Width}x{pixels.Height} titleY={titleY:0.000} captionY={captionY:0.000}";
            File.WriteAllText(result, line);
        }
        catch (Exception ex)
        {
            File.WriteAllText(result, "FAIL " + ex.Message);
        }
    }

    public readonly record struct FramePixels(byte[] Rgba, int Width, int Height);

    static double PeakBrightY(byte[] rgba, int w, int h, double y0, double y1)
    {
        int top = Math.Clamp((int)(h * y0), 0, h - 1);
        int bot = Math.Clamp((int)(h * y1), top + 1, h);
        int bestY = top;
        int best = 0;
        for (int y = top; y < bot; y++)
        {
            int bright = 0;
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                int lum = (rgba[i] * 3 + rgba[i + 1] * 6 + rgba[i + 2]) / 10;
                if (lum >= 180) bright++;
            }
            if (bright > best)
            {
                best = bright;
                bestY = y;
            }
        }
        return best < 8 ? -1 : bestY / (double)h;
    }

    private static partial Task<FramePixels> GrabFrameAsync(string video, double seconds, string pngPath);
}
