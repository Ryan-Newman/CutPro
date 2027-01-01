using Android.OS;
using Android.Views;

namespace CutPro.Mobile;

public static partial class Haptics
{
    static partial void PlayNative(HapticKind kind)
    {
        var activity = Platform.CurrentActivity;
        var view = activity?.Window?.DecorView;
        if (view == null) return;
        var constant = kind switch
        {
            HapticKind.Snap => OperatingSystem.IsAndroidVersionAtLeast(34) ? FeedbackConstants.SegmentTick : FeedbackConstants.ClockTick,
            HapticKind.Selection or HapticKind.Preset or HapticKind.Soft => FeedbackConstants.ClockTick,
            HapticKind.Split or HapticKind.WordsCut => FeedbackConstants.ContextClick,
            HapticKind.TrimGrab => OperatingSystem.IsAndroidVersionAtLeast(30) ? FeedbackConstants.GestureStart : FeedbackConstants.VirtualKey,
            HapticKind.TrimEnd or HapticKind.Warning or HapticKind.Error => OperatingSystem.IsAndroidVersionAtLeast(30) ? FeedbackConstants.Reject : FeedbackConstants.LongPress,
            HapticKind.Reorder => FeedbackConstants.LongPress,
            HapticKind.Like => FeedbackConstants.VirtualKey,
            HapticKind.Success or HapticKind.Step => OperatingSystem.IsAndroidVersionAtLeast(30) ? FeedbackConstants.Confirm : FeedbackConstants.VirtualKey,
            _ => FeedbackConstants.VirtualKey,
        };
        view.PerformHapticFeedback(constant);
    }
}
