#if !IOS && !ANDROID
namespace CutPro.Mobile;

public static partial class Haptics
{
    static partial void PlayNative(HapticKind kind) { }
}
#endif
