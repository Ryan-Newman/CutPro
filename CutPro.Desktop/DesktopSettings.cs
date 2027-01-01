using System.Text.Json;

namespace CutPro.Desktop;

public sealed class DesktopSettings
{
    public string Layout { get; set; } = "B";
    public bool LayoutChosen { get; set; }
    public string Theme { get; set; } = "Black & Gold";
    public string Mode { get; set; } = "Dark";
    public bool TutorialDone { get; set; }

    static string FilePath => Path.Combine(CutPro.AppPaths.Roaming, "desktop-avalonia.json");

    public static DesktopSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<DesktopSettings>(File.ReadAllText(FilePath)) ?? new DesktopSettings();
        }
        catch { }
        return new DesktopSettings();
    }

    public void Save()
    {
        try
        {
            CutPro.AppPaths.EnsureCreated();
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
