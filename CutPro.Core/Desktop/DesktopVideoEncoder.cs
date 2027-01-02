using System.Diagnostics;

namespace CutPro;

/// <summary>
/// Chooses the ffmpeg video encoder for this OS. Mac uses VideoToolbox so an LGPL
/// ffmpeg build can export without libx264. Windows and Linux keep libx264.
/// </summary>
public static class DesktopVideoEncoder
{
    public static string H264 => OperatingSystem.IsMacOS() ? "h264_videotoolbox" : "libx264";

    public static string Hevc => OperatingSystem.IsMacOS() ? "hevc_videotoolbox" : "libx265";

    /// <summary>Encoder arguments after <c>-c:v</c>. VideoToolbox ignores x264 preset/CRF.</summary>
    public static void AddH264(ICollection<string> args, string bitrate = "8M")
    {
        args.Add("-c:v");
        args.Add(H264);
        args.Add("-pix_fmt");
        args.Add("yuv420p");
        if (OperatingSystem.IsMacOS())
        {
            args.Add("-b:v");
            args.Add(bitrate);
            // Software fallback when the runner or Mac has no VideoToolbox session.
            args.Add("-allow_sw");
            args.Add("1");
        }
    }

    public static void AddH264(List<string> args, string bitrate = "8M")
        => AddH264((ICollection<string>)args, bitrate);

    public static string? FindCaptionFont()
    {
        string[] candidates =
        [
            "/System/Library/Fonts/Supplemental/Arial.ttf",
            "/Library/Fonts/Arial.ttf",
            "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
            "/System/Library/Fonts/Helvetica.ttc",
            "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
            @"C:\Windows\Fonts\arial.ttf",
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    public static bool HasEncoder(string ffmpeg, string encoder)
    {
        try
        {
            var psi = new ProcessStartInfo(ffmpeg)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add("-hide_banner");
            psi.ArgumentList.Add("-encoders");
            using var p = Process.Start(psi);
            if (p == null) return false;
            string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            return output.Contains(encoder, StringComparison.Ordinal);
        }
        catch { return false; }
    }
}
