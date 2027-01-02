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
    public const string KeySchema = "vedit.layoutSchema";
    public const string Schema = "2";

    readonly IPrefStore prefs;
    public event Action? Changed;

    public LayoutStore(IPrefStore prefs)
    {
        this.prefs = prefs;
        Migrate();
    }

    void Migrate()
    {
        if (prefs.Get(KeySchema, "") == Schema) return;
        string old = prefs.Get(KeyLayout, "");
        // Schema 1: A Studio Rail, B Guided Steps, C Clip First.
        // Clip First and Guided Steps both continue as Clip Feed 2.0. Studio Rail continues as Studio Bar.
        if (old is "C" or "B" or "")
            prefs.Set(KeyLayout, "B");
        else if (old == "A")
            prefs.Set(KeyLayout, "A");
        prefs.Set(KeySchema, Schema);
    }

    public MobileLayoutKind Layout
    {
        get => DesignTokens.ParseLayout(prefs.Get(KeyLayout, "B"));
        set { prefs.Set(KeyLayout, DesignTokens.LayoutLetter(value)); prefs.Set(KeySchema, Schema); Changed?.Invoke(); }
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

    /// <summary>Kept so older call sites compile. The new directions use their own copy.</summary>
    public bool UsePlainLanguage => false;

    public bool UseSermonTemplate => Layout == MobileLayoutKind.ClipFeed;

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var mem = new MemoryPrefStore();
        var store = new LayoutStore(mem);
        C("default layout B", store.Layout == MobileLayoutKind.ClipFeed);
        C("default dark", store.Mode == ThemeMode.Dark);
        C("first run not done", !store.FirstRunDone);
        store.Layout = MobileLayoutKind.StudioBar;
        C("persist A", new LayoutStore(mem).Layout == MobileLayoutKind.StudioBar);
        store.Mode = ThemeMode.Light;
        C("persist light", new LayoutStore(mem).Mode == ThemeMode.Light);
        store.Layout = MobileLayoutKind.GoldGlass;
        C("persist C", new LayoutStore(mem).Layout == MobileLayoutKind.GoldGlass);
        store.Layout = MobileLayoutKind.ClipFeed;
        store.FirstRunDone = true;
        C("first run sticks", new LayoutStore(mem).FirstRunDone);

        var legacy = new MemoryPrefStore();
        legacy.Set(KeyLayout, "C");
        var migrated = new LayoutStore(legacy);
        C("legacy Clip First becomes Clip Feed", migrated.Layout == MobileLayoutKind.ClipFeed);
        var legacyA = new MemoryPrefStore();
        legacyA.Set(KeyLayout, "A");
        C("legacy Studio Rail stays A", new LayoutStore(legacyA).Layout == MobileLayoutKind.StudioBar);
        return fail;
    }
}
