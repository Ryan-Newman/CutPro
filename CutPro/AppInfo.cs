namespace CutPro;

/// <summary>User-facing product name. The assembly, project files (<c>.cutpro</c>) and <c>%APPDATA%\CutPro</c> stay as they are
/// so existing projects, settings and models keep working.</summary>
public static class AppInfo
{
    public const string Name = "V-Edit";
    /// <summary>Marketing site root (Help menu / About). Point this at your hosted <c>website/</c> folder.</summary>
    public const string Website = "https://vedit.app";
    public const string PrivacyUrl = Website + "/privacy.html";
    public const string LicenseUrl = Website + "/license.html";
    public const string NoticesUrl = Website + "/notices.html";
    public const string DonateUrl = Website + "/#donate";
    /// <summary>Ministry site linked from the title-bar QR (All Glory To God Ministries).</summary>
    public const string MinistryUrl = "https://AllGloryToGodMinistries.org";
    public const string MinistryName = "All Glory To God Ministries";
}
