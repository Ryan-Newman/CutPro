using System.Diagnostics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using CutPro;

namespace CutPro.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Brand.Text = AppInfo.Name;
        Title = $"{AppInfo.Name} · {RuntimeHost.OsLabel}";
        Status.Text = BuildStatus();
        CoreCheck.Text = "Core checks not run yet.";
    }

    static string BuildStatus()
    {
        var tools = FfmpegLocator.Find();
        var sb = new StringBuilder();
        sb.AppendLine(RuntimeHost.Summary());
        sb.AppendLine($"Roaming data: {AppPaths.Roaming}");
        sb.AppendLine($"Local cache:  {AppPaths.Local}");
        sb.AppendLine($"ffmpeg:       {tools.Ffmpeg ?? "(not found on PATH)"}");
        sb.AppendLine($"ffprobe:      {tools.Ffprobe ?? "(not found on PATH)"}");
        if (!RuntimeHost.ShippingEditorAvailable)
            sb.AppendLine("Note: full timeline / preview / export UI is still Windows-only (WPF).");
        return sb.ToString().TrimEnd();
    }

    void OnCoreCheck(object? sender, RoutedEventArgs e)
    {
        var sw = new StringWriter();
        int code = CoreSelfTest.Run(sw);
        CoreCheck.Text = code == 0 ? "Core checks: ALL PASSED" : $"Core checks failed (exit {code}):\n{sw}";
    }

    void OnWebsite(object? sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(AppInfo.Website) { UseShellExecute = true });
        }
        catch
        {
            CoreCheck.Text = $"Open {AppInfo.Website} in a browser.";
        }
    }
}
