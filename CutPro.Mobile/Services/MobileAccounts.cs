using System.Text.Json;
using CutPro;

namespace CutPro.Mobile;

/// <summary>Stores the same bring-your-own OAuth clients the desktop Accounts window uses, then posts from the phone.</summary>
public static class MobileAccounts
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    static string PathName => Path.Combine(FileSystem.AppDataDirectory, "accounts.json");

    public static List<MobileAccount> Load()
    {
        try
        {
            if (File.Exists(PathName))
                return JsonSerializer.Deserialize<List<MobileAccount>>(File.ReadAllText(PathName), Json) ?? Fresh();
        }
        catch { }
        return Fresh();
    }

    static List<MobileAccount> Fresh() =>
        MobilePublish.PlatformIds.Select(id => new MobileAccount { Platform = id }).ToList();

    public static void Save(List<MobileAccount> accounts) =>
        File.WriteAllText(PathName, JsonSerializer.Serialize(accounts, Json));

    public static MobileAccount Get(string platform)
    {
        var all = Load();
        var found = all.FirstOrDefault(a => a.Platform == platform);
        if (found != null) return found;
        var created = new MobileAccount { Platform = platform };
        all.Add(created);
        Save(all);
        return created;
    }

    public static void Put(MobileAccount account)
    {
        var all = Load();
        all.RemoveAll(a => a.Platform == account.Platform);
        all.Add(account);
        Save(all);
    }

    public static async Task ConnectAsync(string platform, string clientId, string clientSecret)
    {
        var account = Get(platform);
        account.ClientId = clientId.Trim();
        account.ClientSecret = clientSecret.Trim();
        if (account.ClientId.Length == 0)
            throw new InvalidOperationException("Paste the Client ID from the developer console first.");
        var (verifier, challenge) = MobilePublish.Pkce();
        string state = Guid.NewGuid().ToString("N");
        string redirect = "vedit://oauth";
        string url = MobilePublish.AuthorizeUrl(platform, account.ClientId, redirect, challenge, state);
        var result = await WebAuthenticator.Default.AuthenticateAsync(new Uri(url), new Uri(redirect));
        if (!result.Properties.TryGetValue("code", out var code) || string.IsNullOrEmpty(code))
            throw new InvalidOperationException("Sign-in was cancelled.");
        if (result.Properties.TryGetValue("state", out var back) && back != state)
            throw new InvalidOperationException("Sign-in state did not match. Try Connect again.");
        await MobilePublish.ExchangeAsync(account, code, redirect, verifier, CancellationToken.None);
        Put(account);
    }
}
