using CutPro;

namespace CutPro.Mobile;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
		var store = new LayoutStore(new MauiPrefs());
		if (ShotRunner.Active)
		{
			store.Layout = DesignTokens.ParseLayout(Environment.GetEnvironmentVariable("VEDIT_LAYOUT") ?? "C");
			store.Mode = DesignTokens.ParseMode(Environment.GetEnvironmentVariable("VEDIT_MODE") ?? "dark");
		}
		ThemeService.Bind(store);
		UserAppTheme = store.Mode == ThemeMode.Light ? AppTheme.Light : AppTheme.Dark;
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		return new Window(new RootPage()) { Title = "V-Edit" };
	}
}
