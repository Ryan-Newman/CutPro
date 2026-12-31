using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace CutPro;

/// <summary>Help → How to… — common through advanced techniques (honest to what V-Edit can do today).</summary>
public static class HowToGuide
{
    public static void Show(MainWindow win)
    {
        var w = new Window
        {
            Title = "How to — popular video techniques",
            Width = 640,
            Height = 720,
            MinWidth = 520,
            MinHeight = 480,
            Owner = win,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.Transparent,
        };
        WindowFit.Attach(w);
        var root = new Border { Padding = new Thickness(16), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
        root.SetResourceReference(Border.BackgroundProperty, "B.Popup.Bg");
        root.SetResourceReference(Border.BorderBrushProperty, "B.Popup.Border");
        var doc = new FlowDocument { FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 13, PagePadding = new Thickness(4) };
        void H(string t) => doc.Blocks.Add(new Paragraph(new Run(t)) { FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4) });
        void P(string t) => doc.Blocks.Add(new Paragraph(new Run(t)) { Margin = new Thickness(0, 0, 0, 8), TextAlignment = TextAlignment.Left });
        void Li(string t) => doc.Blocks.Add(new Paragraph(new Run("• " + t)) { Margin = new Thickness(8, 0, 0, 4) });

        H("Quick cuts & retention");
        Li("Use Sequence → Auto-edit… (Low) to ripple-remove long pauses using the transcript, or gaps between V1 clips.");
        Li("Markers → Copy YouTube Chapters after naming chapter markers; Publish uses the same text.");
        Li("Publish → Intro & Hook… or Sequence → Viral Video Template… for intro / hook / ending structure on the timeline.");

        H("Text mask — video only inside your words");
        P("V-Edit can do this today with a text title on a track above your footage:");
        Li("Add a Title, type your word or phrase, and open Effect Controls → Text mask → Reveal (video shows through the letters).");
        Li("For a hollow outline look, choose Cut-out instead of Reveal.");
        Li("Place the masked title on V2 (or higher); keep your main video on V1. Preview and export match (see --fxtest “text mask”).");
        var tryBtn = new Button { Content = "Add example mask title on V2", Margin = new Thickness(0, 6, 0, 10), Padding = new Thickness(12, 5, 12, 5), HorizontalAlignment = HorizontalAlignment.Left };
        tryBtn.SetResourceReference(Button.StyleProperty, "Primary");
        tryBtn.Click += (_, _) => win.AddHowToTextMaskExample();
        doc.Blocks.Add(new BlockUIContainer(tryBtn));

        H("Motion & emphasis");
        Li("Titles panel → pick a style; Effect Controls → Text animation → Pop by word for kinetic captions.");
        Li("Library → Transitions: drag a transition to a cut, or Ctrl+D for the default dissolve.");
        Li("Effect Controls → Lumetri color or Library looks for teal-and-orange style grades.");

        H("Vertical & Shorts");
        Li("Program monitor: Auto-create Shorts, or Publish → Auto-create Shorts… — enable Auto-edit there before creating sequences.");
        Li("Format chip → Shorts 9:16; Layout Fill + Auto reframe on V1 to keep the subject in frame.");

        H("Advanced (when you need more)");
        Li("Node Comp and OCIO: see Help → Advanced Tutorial…");
        Li("Object masks with AI: Select object on the Program monitor (model downloads once to this PC).");

        var viewer = new FlowDocumentScrollViewer { Document = doc, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        root.Child = viewer;
        w.Content = root;
        w.Show();
    }
}

public partial class MainWindow
{
    internal void AddHowToTextMaskExample()
    {
        ed.AddTitle(TextRole.Title);
        var t = ed.Clips.Last(c => c.Kind == ClipKind.Text);
        ed.Edit(() =>
        {
            t.Text = "MASK";
            t.Mask = MaskMode.Reveal;
            t.Style = StyleLibrary.Get("Bold Impact").Clone();
            t.Style.Size = 180;
            t.Y = 50;
        });
        SetTask("Example text mask added — select it and scrub the timeline to preview.", 4500);
    }
}