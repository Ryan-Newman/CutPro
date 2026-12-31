using UIKit;

namespace CutPro.Mobile;

public static partial class Haptics
{
    static partial void PlayNative(HapticKind kind)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            switch (kind)
            {
                case HapticKind.Selection:
                case HapticKind.Snap:
                case HapticKind.Preset:
                    new UISelectionFeedbackGenerator().SelectionChanged();
                    break;
                case HapticKind.Split:
                case HapticKind.WordsCut:
                    new UIImpactFeedbackGenerator(UIImpactFeedbackStyle.Rigid).ImpactOccurred();
                    break;
                case HapticKind.TrimGrab:
                case HapticKind.Step:
                case HapticKind.Like:
                    new UIImpactFeedbackGenerator(UIImpactFeedbackStyle.Light).ImpactOccurred();
                    break;
                case HapticKind.Reorder:
                    new UIImpactFeedbackGenerator(UIImpactFeedbackStyle.Medium).ImpactOccurred();
                    break;
                case HapticKind.Soft:
                    new UIImpactFeedbackGenerator(UIImpactFeedbackStyle.Soft).ImpactOccurred();
                    break;
                case HapticKind.TrimEnd:
                case HapticKind.Warning:
                    new UINotificationFeedbackGenerator().NotificationOccurred(UINotificationFeedbackType.Warning);
                    break;
                case HapticKind.Success:
                    new UINotificationFeedbackGenerator().NotificationOccurred(UINotificationFeedbackType.Success);
                    break;
                case HapticKind.Error:
                    new UINotificationFeedbackGenerator().NotificationOccurred(UINotificationFeedbackType.Error);
                    break;
            }
        });
    }
}
