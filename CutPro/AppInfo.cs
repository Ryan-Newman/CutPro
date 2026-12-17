namespace CutPro;

/// <summary>User-facing product name. The assembly, project files (<c>.cutpro</c>) and <c>%APPDATA%\CutPro</c> stay as they are
/// so existing projects, settings and models keep working.</summary>
public static class AppInfo
{
    public const string Name = "V-Edit";
    /// <summary>Installed marketing version. Keep this, <c>CutPro.csproj</c> <c>Version</c>, <c>website/release.json</c>, and
    /// <c>installer/vedit.iss</c> on the same value. Publish fails if they drift.</summary>
    public const string Version = "1.0.1";
    /// <summary>Marketing site root (Help menu / About / download page). The live host is <c>https://v-edit.app</c>.</summary>
    public const string Website = "https://v-edit.app";
    public const string ReleaseUrl = Website + "/release.json";
    public const string DownloadUrl = Website + "/#download";
    public const string PrivacyUrl = Website + "/privacy.html";
    public const string LicenseUrl = Website + "/license.html";
    public const string NoticesUrl = Website + "/notices.html";
    public const string SuggestUrl = Website + "/suggest.html";
    public const string DonateUrl = Website + "/#donate";
    /// <summary>Ministry site linked from the title-bar QR (All Glory To God Ministries).</summary>
    public const string MinistryUrl = "https://AllGloryToGodMinistries.org";
    public const string MinistryName = "All Glory To God Ministries";
}
