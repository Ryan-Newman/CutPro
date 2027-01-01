using CutPro;

namespace CutPro.Mobile;

public sealed class MauiPrefs : IPrefStore
{
    public string Get(string key, string fallback) => Preferences.Default.Get(key, fallback);
    public void Set(string key, string value) => Preferences.Default.Set(key, value);
    public bool GetBool(string key, bool fallback) => Preferences.Default.Get(key, fallback);
    public void SetBool(string key, bool value) => Preferences.Default.Set(key, value);
}
