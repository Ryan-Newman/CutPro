namespace CutPro.Mobile;

public enum HapticKind
{
    Selection, Snap, Split, TrimGrab, TrimEnd, Reorder, Preset, Success, Error, Warning,
    Soft, Like, Step, WordsCut
}

public static partial class Haptics
{
    public static void Play(HapticKind kind)
    {
        try { PlayNative(kind); } catch { /* haptics never carry meaning alone */ }
    }

    static partial void PlayNative(HapticKind kind);
}
