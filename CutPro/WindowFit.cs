using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;

namespace CutPro;

/// <summary>Keeps windows usable on a 1280×720 display, including 150% DPI (logical work area ≈ 853×480).</summary>
static class WindowFit
{
    public static void Attach(Window w) => w.Loaded += (_, _) => Apply(w);

    public static void Apply(Window w)
    {
        var wa = SystemParameters.WorkArea;
        if (wa.Width < 200 || wa.Height < 200) return;
        if (w.MinWidth > wa.Width) w.MinWidth = Math.Max(320, wa.Width);
        if (w.MinHeight > wa.Height) w.MinHeight = Math.Max(240, wa.Height);
        if (!double.IsNaN(w.Width) && w.Width > wa.Width) w.Width = wa.Width;
        if (!double.IsNaN(w.Height) && w.Height > wa.Height) w.Height = wa.Height;
        if (w.WindowState != WindowState.Normal) return;
        if (w.Left < wa.Left) w.Left = wa.Left;
        if (w.Top < wa.Top) w.Top = wa.Top;
        if (w.Left + w.ActualWidth > wa.Right) w.Left = Math.Max(wa.Left, wa.Right - Math.Max(w.ActualWidth, w.Width));
        if (w.Top + w.ActualHeight > wa.Bottom) w.Top = Math.Max(wa.Top, wa.Bottom - Math.Max(w.ActualHeight, w.Height));
    }

    /// <summary>Caption close control for glass windows that hide the system chrome (Backdrop strips WS_SYSMENU).</summary>
    public static Button CloseButton(Window w, string name = "Close")
    {
        var close = new Button
        {
            Content = "\uE8BB",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            Width = 36,
            Height = 30,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = name,
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        close.SetResourceReference(FrameworkElement.StyleProperty, "Icon");
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        AutomationProperties.SetName(close, name);
        close.Click += (_, _) => w.Close();
        return close;
    }
}
