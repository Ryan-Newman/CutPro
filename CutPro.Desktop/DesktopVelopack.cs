using Velopack;

namespace CutPro.Desktop;

/// <summary>Applies a downloaded Mac update. Velopack replaces the .app when this install was packed by Velopack.</summary>
public static class DesktopVelopack
{
    public static string Apply(string packagePath)
    {
        if (!OperatingSystem.IsMacOS())
            return "Mac updates run on macOS. The current install was not changed.";
        if (!File.Exists(packagePath))
            return "The downloaded Mac package is missing. The current install was not changed.";

        try
        {
            var mgr = new UpdateManager(packagePath);
            if (!mgr.IsInstalled)
                return "This copy of V-Edit was not installed by Velopack, so the downloaded package was kept at " + packagePath + ". The current install was not changed.";

            var update = mgr.CheckForUpdates();
            if (update == null)
                return "Velopack did not find a newer Mac package. The current install was not changed.";
            mgr.DownloadUpdates(update);
            mgr.ApplyUpdatesAndRestart(update);
            return "The Mac update is installing. V-Edit will restart.";
        }
        catch (Exception ex)
        {
            return "The Mac update could not be applied: " + ex.Message + " The current install was not changed.";
        }
    }
}
