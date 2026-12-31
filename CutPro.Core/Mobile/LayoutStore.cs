namespace CutPro;

/// <summary>Tiny key/value store so layout and theme persist without MAUI in unit tests.</summary>
public interface IPrefStore
{
    string Get(string key, string fallback);
    void Set(string key, string value);
    bool GetBool(string key, bool fallback);
    void SetBool(string key, bool value);
}

public sealed class MemoryPrefStore : IPrefStore
{
    readonly Dictionary<string, string> map = new(StringComparer.Ordinal);
    public string Get(string key, string fallback) => map.TryGetValue(key, out var v) ? v : fallback;
    public void Set(string key, string value) => map[key] = value;
    public bool GetBool(string key, bool fallback) =>
        map.TryGetValue(key, out var v) ? v is "1" or "true" or "True" : fallback;
    public void SetBool(string key, bool value) => map[key] = value ? "1" : "0";
}

/// <summary>Persisted layout (A/B/C), theme, first-run, and Reduce Motion flags.</summary>
public sealed class LayoutStore
{
    public const string KeyLayout = "vedit.layout";
    public const string KeyMode = "vedit.mode";
    public const string KeyFirstRun = "vedit.firstRunDone";
    public const string KeyReduceMotion = "vedit.reduceMotion";
    public const string KeyReduceTransparency = "vedit.reduceTransparency";

    readonly IPrefStore prefs;
    public event Action? Changed;

    public LayoutStore(IPrefStore prefs) => this.prefs = prefs;

    public MobileLayoutKind Layout
    {
        get => DesignTokens.ParseLayout(prefs.Get(KeyLayout, "C"));
        set { prefs.Set(KeyLayout, value switch { MobileLayoutKind.StudioRail => "A", MobileLayoutKind.GuidedSteps => "B", _ => "C" }); Changed?.Invoke(); }
    }

    public ThemeMode Mode
    {
        get => DesignTokens.ParseMode(prefs.Get(KeyMode, "dark"));
        set { prefs.Set(KeyMode, value == ThemeMode.Light ? "light" : "dark"); Changed?.Invoke(); }
    }

    public bool FirstRunDone
    {
        get => prefs.GetBool(KeyFirstRun, false);
        set { prefs.SetBool(KeyFirstRun, value); Changed?.Invoke(); }
    }

    public bool ReduceMotion
    {
        get => prefs.GetBool(KeyReduceMotion, false);
        set { prefs.SetBool(KeyReduceMotion, value); Changed?.Invoke(); }
    }

    public bool ReduceTransparency
    {
        get => prefs.GetBool(KeyReduceTransparency, false);
        set { prefs.SetBool(KeyReduceTransparency, value); Changed?.Invoke(); }
    }

    public Palette Colors => DesignTokens.PaletteOf(Layout, Mode);

    /// <summary>Clip First first-run uses Guided Steps plain language and the Sermon clip template.</summary>
    public bool UsePlainLanguage => Layout == MobileLayoutKind.GuidedSteps || (Layout == MobileLayoutKind.ClipFirst && !FirstRunDone);

    public bool UseSermonTemplate => Layout == MobileLayoutKind.GuidedSteps || Layout == MobileLayoutKind.ClipFirst;

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var mem = new MemoryPrefStore();
        var store = new LayoutStore(mem);
        C("default layout C", store.Layout == MobileLayoutKind.ClipFirst);
        C("default dark", store.Mode == ThemeMode.Dark);
        C("first run not done", !store.FirstRunDone);
        C("C first-run uses plain language", store.UsePlainLanguage);
        store.Layout = MobileLayoutKind.StudioRail;
        C("persist A", new LayoutStore(mem).Layout == MobileLayoutKind.StudioRail);
        store.Mode = ThemeMode.Light;
        C("persist light", new LayoutStore(mem).Mode == ThemeMode.Light);
        store.Layout = MobileLayoutKind.ClipFirst;
        store.FirstRunDone = true;
        C("after first run C drops forced plain language", !store.UsePlainLanguage);
        store.Layout = MobileLayoutKind.GuidedSteps;
        C("B always plain language", store.UsePlainLanguage);
        C("sermon template on C and B", store.UseSermonTemplate);
        store.Layout = MobileLayoutKind.StudioRail;
        C("A does not force sermon template", !store.UseSermonTemplate);
        return fail;
    }
}
