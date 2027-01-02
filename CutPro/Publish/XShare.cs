using System.Collections.Specialized;
using System.Diagnostics;
using System.Windows;

namespace CutPro;

/// <summary>Free X hand-off: fill the caption on x.com, reveal the video, and put the file on the clipboard.
/// The paid API uploader in <see cref="Uploaders"/> is unchanged and stays behind Use X API (paid).</summary>
public static class XShare
{
    public const string Toast = "Caption is filled in — drag or paste the video into X";
    public const string ManualShare = "needs manual share";
    public const int Limit = 280;

    /// <summary>Tests replace these so a headless run does not open a browser, Explorer, or the clipboard.</summary>
    public static Action<string>? OpenBrowser;
    public static Action<string>? RevealFile;
    public static Action<string>? CopyFileDrop;

    /// <summary>Caption plus hashtags, trimmed so X's counter stays within 280 (links count as 23, emoji as 2).</summary>
    public static string Caption(string? text)
    {
        text ??= "";
        var p = Platforms.Get("x");
        if (Platforms.Length(p, "text", text) <= Limit) return text;
        int cut = text.Length;
        while (cut > 0 && Platforms.Length(p, "text", text[..cut]) > Limit)
        {
            cut--;
            if (cut > 0 && char.IsLowSurrogate(text[cut])) cut--;
        }
        return text[..cut];
    }

    public static string IntentUrl(string? text) =>
        "https://x.com/intent/post?text=" + Uri.EscapeDataString(Caption(text));

    /// <summary>Opens the X composer with the caption, reveals the video, and copies it as a file drop list.</summary>
    public static string Share(string file, string? text)
    {
        string url = IntentUrl(text);
        (OpenBrowser ?? OpenDefault)(url);
        (RevealFile ?? RevealDefault)(file);
        (CopyFileDrop ?? CopyDefault)(file);
        return url;
    }

    static void OpenDefault(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    static void RevealDefault(string file) =>
        Process.Start("explorer.exe", $"/select,\"{file}\"");

    static void CopyDefault(string file)
    {
        var drop = new StringCollection { file };
        Clipboard.SetFileDropList(drop);
    }
}
