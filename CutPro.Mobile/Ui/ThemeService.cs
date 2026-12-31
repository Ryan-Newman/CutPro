using CutPro;

namespace CutPro.Mobile;

/// <summary>Writes design tokens into Application resources so layouts and modes swap cleanly.</summary>
public static class ThemeService
{
    public static LayoutStore Store { get; private set; } = new(new MauiPrefs());

    public static void Bind(LayoutStore store)
    {
        Store = store;
        store.Changed += Apply;
        Apply();
    }

    public static Palette Pal => Store.Colors;

    public static Color C(string hex) => Color.FromArgb(hex);

    public static void Apply()
    {
        var app = Application.Current;
        if (app == null) return;
        app.UserAppTheme = Store.Mode == ThemeMode.Light ? AppTheme.Light : AppTheme.Dark;
        var map = DesignTokens.ColorMap(Store.Layout, Store.Mode);
        foreach (var kv in map)
        {
            var color = Color.FromArgb(kv.Value);
            app.Resources[kv.Key] = color;
            app.Resources[kv.Key + "Brush"] = new SolidColorBrush(color);
        }
        var layout = Store.Layout;
        app.Resources["ScreenMargin"] = DesignTokens.ScreenMargin(layout);
        app.Resources["RadiusClip"] = DesignTokens.RadiusClip(layout);
        app.Resources["RadiusControl"] = DesignTokens.RadiusControl(layout);
        app.Resources["RadiusCard"] = DesignTokens.RadiusCard(layout);
        app.Resources["RadiusSheet"] = DesignTokens.RadiusSheet(layout);
        app.Resources["PrimaryButtonHeight"] = DesignTokens.PrimaryButtonHeight(layout);
        app.Resources["TrackHeight"] = DesignTokens.TrackHeight(layout);
        app.Resources["MinTouch"] = DeviceInfo.Platform == DevicePlatform.Android ? DesignTokens.MinTouchAndroid : DesignTokens.MinTouchIos;
        app.Resources["FontUi"] = DesignTokens.FontFile(layout, 400);
        app.Resources["FontUiBold"] = DesignTokens.FontFile(layout, 700);
        app.Resources["FontWordmark"] = DesignTokens.WordmarkFont;
        foreach (var t in DesignTokens.TypeScale(layout))
            app.Resources["Type." + t.Name.Replace(" ", "")] = t.Size;
        var space = DesignTokens.Spacing(layout);
        for (int i = 0; i < space.Count; i++)
            app.Resources["Space" + i] = space[i];
        var shadow = DesignTokens.CardShadow(layout, Store.Mode);
        app.Resources["CardShadowY"] = shadow.y;
        app.Resources["CardShadowBlur"] = shadow.blur;
        app.Resources["CardShadowOpacity"] = shadow.opacity;
    }

    public static double Type(string name)
    {
        try { return DesignTokens.TypeSize(Store.Layout, name); }
        catch { return DesignTokens.TypeScale(Store.Layout)[0].Size; }
    }

    public static string Font(int weight = 400) => DesignTokens.FontFile(Store.Layout, weight);

    public static bool ReduceMotion =>
        Store.ReduceMotion || MotionOff();

    static bool MotionOff()
    {
        try
        {
#if IOS
            return UIKit.UIAccessibility.IsReduceMotionEnabled;
#elif ANDROID
            var cr = Android.App.Application.Context.ContentResolver;
            float scale = Android.Provider.Settings.Global.GetFloat(cr, Android.Provider.Settings.Global.AnimatorDurationScale, 1f);
            return scale == 0f;
#else
            return false;
#endif
        }
        catch { return false; }
    }

    public static uint MotionMs(string name)
    {
        var row = DesignTokens.Motion(Store.Layout).FirstOrDefault(m => m.Name == name)
                  ?? DesignTokens.Motion(Store.Layout)[0];
        if (ReduceMotion) return 120;
        return (uint)Math.Max(0, row.DurationMs);
    }
}
