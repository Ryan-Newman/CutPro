using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace CutPro.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    static void AttachMacMenu(MainWindow win)
    {
        var menu = new Avalonia.Controls.NativeMenu();
        var app = new Avalonia.Controls.NativeMenuItem("V-Edit");
        var appMenu = new Avalonia.Controls.NativeMenu();
        appMenu.Add(new Avalonia.Controls.NativeMenuItem("About V-Edit"));
        appMenu.Add(new Avalonia.Controls.NativeMenuItem("Settings…") { Gesture = Avalonia.Input.KeyGesture.Parse("Cmd+,") });
        appMenu.Add(new Avalonia.Controls.NativeMenuItemSeparator());
        appMenu.Add(new Avalonia.Controls.NativeMenuItem("Quit V-Edit") { Gesture = Avalonia.Input.KeyGesture.Parse("Cmd+Q") });
        app.Menu = appMenu;
        menu.Add(app);
        foreach (var name in new[] { "File", "Edit", "Clip", "Timeline", "View", "Window", "Help" })
            menu.Add(new Avalonia.Controls.NativeMenuItem(name) { Menu = new Avalonia.Controls.NativeMenu() });
        Avalonia.Controls.NativeMenu.SetMenu(win, menu);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var win = new MainWindow();
            desktop.MainWindow = win;
            if (OperatingSystem.IsMacOS())
                AttachMacMenu(win);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
