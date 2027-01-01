namespace CutPro;

/// <summary>Apple notarization credentials for the Mac beta. Missing values skip the step; they never fail the build.</summary>
public static class MacNotary
{
    public const string TeamId = "PDYN5D22ZR";
    public const string SignIdentity = "Developer ID Application: Ryan Newman (PDYN5D22ZR)";

    public static bool Ready(string? appleId, string? teamId, string? appPassword)
        => !string.IsNullOrWhiteSpace(appleId)
           && !string.IsNullOrWhiteSpace(teamId)
           && !string.IsNullOrWhiteSpace(appPassword);

    public static string SkipReason(string? appleId, string? teamId, string? appPassword)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(appleId)) missing.Add("APPLE_ID");
        if (string.IsNullOrWhiteSpace(teamId)) missing.Add("APPLE_TEAM_ID");
        if (string.IsNullOrWhiteSpace(appPassword)) missing.Add("APPLE_APP_PASSWORD");
        return missing.Count == 0 ? "" : "Notarization skipped: missing " + string.Join(", ", missing) + ".";
    }

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void One(string name, bool ok, string detail = "")
        {
            check(name, ok, detail);
            if (!ok) fail++;
        }

        One("notarization waits for Apple ID, team ID, and app password", !Ready("", TeamId, "pw") && !Ready("a@b.c", TeamId, ""));
        One("notarization runs only when all three credentials are present", Ready("ryan@example.com", TeamId, "app-specific"));
        One("skip reason names the missing app-specific password", SkipReason("ryan@example.com", TeamId, null).Contains("APPLE_APP_PASSWORD"));
        One("Developer ID identity names Ryan Newman and the team", SignIdentity.Contains("Ryan Newman") && SignIdentity.Contains(TeamId));
        return fail;
    }
}
