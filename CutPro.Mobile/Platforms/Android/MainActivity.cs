using Android.App;
using Android.Content.PM;
using Android.OS;

namespace CutPro.Mobile;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // CI screenshot runs pass layout and mode as intent extras.
        if (Intent?.GetStringExtra("VEDIT_SHOTS") == "1")
        {
            Preferences.Default.Set("vedit.shots", true);
            Preferences.Default.Set("vedit.smoke", false);
            Preferences.Default.Set("vedit.exportCheck", false);
            Preferences.Default.Set("vedit.shotLayout", Intent.GetStringExtra("VEDIT_LAYOUT") ?? "C");
            Preferences.Default.Set("vedit.shotMode", Intent.GetStringExtra("VEDIT_MODE") ?? "dark");
        }
        else if (Intent?.GetStringExtra("VEDIT_IMPORT") == "1")
        {
            Preferences.Default.Set("vedit.import", true);
            Preferences.Default.Set("vedit.smoke", false);
            Preferences.Default.Set("vedit.shots", false);
            Preferences.Default.Set("vedit.exportCheck", false);
            Preferences.Default.Set("vedit.shotLayout", "B");
            Preferences.Default.Set("vedit.shotMode", "dark");
            Preferences.Default.Set("vedit.importFile", Intent.GetStringExtra("VEDIT_IMPORT_FILE") ?? "");
        }
        else if (Intent?.GetStringExtra("VEDIT_SMOKE") == "1")
        {
            Preferences.Default.Set("vedit.smoke", true);
            Preferences.Default.Set("vedit.shots", false);
            Preferences.Default.Set("vedit.exportCheck", false);
            Preferences.Default.Set("vedit.shotLayout", Intent.GetStringExtra("VEDIT_LAYOUT") ?? "B");
            Preferences.Default.Set("vedit.shotMode", Intent.GetStringExtra("VEDIT_MODE") ?? "dark");
        }
        else
        {
            Preferences.Default.Set("vedit.shots", false);
            Preferences.Default.Set("vedit.smoke", false);
            Preferences.Default.Set("vedit.import", false);
        }
        if (Intent?.GetStringExtra("VEDIT_EXPORT_CHECK") == "1")
        {
            Preferences.Default.Set("vedit.exportCheck", true);
            Preferences.Default.Set("vedit.shots", false);
            Preferences.Default.Set("vedit.smoke", false);
        }
        base.OnCreate(savedInstanceState);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Android.Content.Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        VideoImport.OnPickerResult(requestCode, resultCode, data);
    }
}
