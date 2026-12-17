namespace CutPro;

/// <summary>
/// In-app Support/Donate path matching the website: first action shows the prayer prompt and does not open Stripe;
/// Continue or a second Support/Donate action opens the live Payment Link. V-Edit stays free — support does not unlock features.
/// </summary>
public static class SupportDonate
{
    /// <summary>Live Stripe Payment Link (same URL as <c>website/site.js</c> / the site Continue button).</summary>
    public const string PayUrl = "https://buy.stripe.com/4gMdR86XFgfvgos4MngUM00";

    public const string Title = "Support/Donate";

    /// <summary>Section + prayer copy from the public site Support/Donate block (English, as published).</summary>
    public const string Message =
        "V-Edit stays completely free. Support does not unlock features.\n\n"
        + "The owner is reaching people with the Gospel (evangelism) and has a passion to preach Jesus. "
        + "For now the finances support the owner as a developer. The owner can choose which ministries to fund, through prayerful consideration.\n\n"
        + "Prayerful consideration is HIGHLY suggested.\n\n"
        + "Ask the Lord if this is something your funds/finances should go to, is this a seed the Lord wants you to plant? "
        + "If so, make sure to pray over this financial seed for it to reach the people the Lord wants it to reach. "
        + "Also pray for me (the app owner) use the funds (and orient my thinking and decisions) in the best way possible to advance the Kingdom of God!";

    /// <summary>True after the prayer has been shown in this process (matches the site revealing <c>#support-prayer</c>).</summary>
    public static bool PrayerShown { get; private set; }

    /// <summary>Test / screenshot hook: when set, called instead of starting a browser for <see cref="PayUrl"/>.</summary>
    public static Action<string>? OpenUrlHook;

    /// <summary>Resets the first-click prayer state (tests).</summary>
    public static void Reset() => PrayerShown = false;

    /// <summary>
    /// Website <c>chooseSupport</c>: if the prayer is still hidden, show it and return without opening Stripe;
    /// once shown, open the Payment Link. <paramref name="showPrayer"/> should present the prayer UI and return
    /// <c>true</c> when the user chooses Continue (open Stripe now), or <c>false</c> when they dismiss it
    /// (Stripe stays closed until a later Support/Donate click).
    /// </summary>
    public static void Choose(Func<bool> showPrayer, Action openPay)
    {
        if (PrayerShown)
        {
            openPay();
            return;
        }
        PrayerShown = true;
        if (showPrayer()) openPay();
    }

    /// <summary>Opens <see cref="PayUrl"/> via <see cref="OpenUrlHook"/> when set, otherwise the OS shell.</summary>
    public static void OpenPayUrl()
    {
        if (OpenUrlHook != null) { OpenUrlHook(PayUrl); return; }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(PayUrl) { UseShellExecute = true }); }
        catch (Exception ex) { ShowError?.Invoke("Could not open the link:\n" + ex.Message); }
    }

    /// <summary>Optional UI hook for open failures (WPF wires this to <c>Alert.Show</c>).</summary>
    public static Action<string>? ShowError;
}
