using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using CutPro;

namespace CutPro.Desktop;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // macOS reads this for the menu bar title and for Hide / Quit. The default is "Avalonia Application".
        Name = AppInfo.Name;
    }

    static void AttachMacMenu(MainWindow win)
    {
        var menu = new NativeMenu();
        var app = new NativeMenuItem(AppInfo.Name);
        var appMenu = new NativeMenu();
        var about = new NativeMenuItem("About " + AppInfo.Name);
        about.Click += (_, _) => win.ShowAbout();
        appMenu.Add(about);
        var settings = new NativeMenuItem("Settings…") { Gesture = Avalonia.Input.KeyGesture.Parse("Cmd+,") };
        settings.Click += (_, _) => win.ShowSettingsFromMenu();
        appMenu.Add(settings);
        appMenu.Add(new NativeMenuItemSeparator());
        // macOS inserts Hide V-Edit, Hide Others, and Show All from Application.Name.
        var quit = new NativeMenuItem("Quit " + AppInfo.Name) { Gesture = Avalonia.Input.KeyGesture.Parse("Cmd+Q") };
        quit.Click += (_, _) =>
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.Shutdown();
            else
                win.Close();
        };
        appMenu.Add(quit);
        app.Menu = appMenu;
        menu.Add(app);
        foreach (var name in new[] { "File", "Edit", "Clip", "Timeline", "View", "Window", "Help" })
            menu.Add(new NativeMenuItem(name) { Menu = new NativeMenu() });
        NativeMenu.SetMenu(win, menu);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var win = new MainWindow();
            desktop.MainWindow = win;
            if (OperatingSystem.IsMacOS())
                AttachMacMenu(win);
            // Subscribe before the window opens. macOS delivers Finder / Open With files as a
            // startup activation, and a late handler misses a cold launch.
            if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
            {
                activatable.Activated += (_, e) =>
                {
                    if (e is not FileActivatedEventArgs fileArgs) return;
                    foreach (var file in fileArgs.Files)
                    {
                        var path = DesktopOpenQueue.LocalPath(file);
                        if (path != null) win.ReceiveOpenFile(path);
                    }
                };
            }
            if (desktop.Args != null)
            {
                foreach (var arg in desktop.Args)
                {
                    if (arg.StartsWith('-') || arg.StartsWith("-psn_", StringComparison.Ordinal)) continue;
                    if (File.Exists(arg)) win.ReceiveOpenFile(arg);
                }
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
