using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CutPro;

/// <summary>A platform connection: the user's own developer-app credentials, OAuth tokens and what the platform told us
/// (account name, Page / Instagram account / board ids), plus publishing preferences (auto-upload, field defaults).</summary>
public sealed class Account
{
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string? AccessToken { get; set; }
    public string? RefreshToken { get; set; }
    public DateTime? Expires { get; set; }
    public string? UserName { get; set; }
    public Dictionary<string, string> Extra { get; set; } = new();
    public bool AutoUpload { get; set; }
    /// <summary>X only. Off by default: posting uses the free website hand-off. On restores the paid X API uploader.</summary>
    public bool UseXApi { get; set; }
    public Dictionary<string, string> Defaults { get; set; } = new();
    public bool Connected => !string.IsNullOrEmpty(AccessToken);
}

/// <summary>Connections for every platform, stored in %APPDATA%\CutPro\accounts.dat encrypted with Windows DPAPI (only this
/// Windows user can read it). OAuth 2.0 authorization-code flow with PKCE in the user's browser; the redirect comes back to
/// a listener on 127.0.0.1:53682. Meta requires an HTTPS redirect, so Facebook and Instagram use
/// https://v-edit.app/callback, which forwards the query to that listener. TikTok Desktop keeps the loopback redirect.</summary>
public static class Accounts
{
    public const int Port = 53682;
    /// <summary>Exact redirect registered for Meta. The same string is sent in the authorize request and the token exchange.</summary>
    public const string RelayRedirect = "https://v-edit.app/callback";
    /// <summary>Loopback redirect for platforms that accept http://127.0.0.1, including TikTok Desktop.</summary>
    public static string LoopbackRedirect => $"http://127.0.0.1:{Port}/callback";
    /// <summary>Opens the sign-in page (tests replace it with a scripted "browser").</summary>
    public static Action<string> OpenBrowser = url => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
    /// <summary>Meta (Facebook, Instagram) rejects a loopback redirect. TikTok Desktop and the other platforms keep the local listener.</summary>
    public static bool UsesRelay(PlatformDef p) => p.Id is "facebook" or "instagram";
    public static string Redirect(PlatformDef p) => UsesRelay(p) ? RelayRedirect : LoopbackRedirect;
    static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CutPro", "accounts.dat");
    static Dictionary<string, Account>? all;
    /// <summary>Tests: a folder for the accounts file instead of %APPDATA%.</summary>
    public static string? StoreOverride;
    static string Store => StoreOverride != null ? Path.Combine(StoreOverride, "accounts.dat") : FilePath;

    public static Dictionary<string, Account> All
    {
        get
        {
            if (all != null) return all;
            try { all = File.Exists(Store) ? JsonSerializer.Deserialize<Dictionary<string, Account>>(PlatformServices.Secrets.Unprotect(File.ReadAllBytes(Store))) : null; }
            catch { all = null; }
            return all ??= new();
        }
    }
    public static Account Get(string id) { if (!All.TryGetValue(id, out var a)) All[id] = a = new Account(); return a; }
    public static void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Store)!);
        File.WriteAllBytes(Store, PlatformServices.Secrets.Protect(JsonSerializer.SerializeToUtf8Bytes(All)));
    }
    public static void Reload() => all = null;
    public static void Disconnect(string id)
    {
        var a = Get(id);
        a.AccessToken = a.RefreshToken = a.UserName = null; a.Expires = null; a.Extra.Clear();
        Save();
    }

    // ---------------- OAuth ----------------
    static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    static readonly object SignInLock = new();
    static CancellationTokenSource? activeSignIn;
    static TaskCompletionSource? activeSignInStopped;

    /// <summary>Stops a sign-in that is still waiting for the browser, and waits until its loopback listener has released the port.</summary>
    static async Task ReplaceActiveSignInAsync()
    {
        CancellationTokenSource? previous;
        Task? stopped;
        lock (SignInLock)
        {
            previous = activeSignIn;
            stopped = activeSignInStopped?.Task;
        }
        if (previous == null) return;
        try { previous.Cancel(); } catch (ObjectDisposedException) { }
        if (stopped != null) await stopped.WaitAsync(TimeSpan.FromSeconds(5));
    }

    /// <summary>Opens the platform's sign-in page and waits (up to 5 minutes) for the redirect. Then stores the tokens and
    /// fetches the account details the uploads need.</summary>
    public static async Task ConnectAsync(PlatformDef p, CancellationToken ct)
    {
        var a = Get(p.Id);
        if (p.Auth is not { } auth) throw new InvalidOperationException($"{p.Name} needs no connection.");
        if (string.IsNullOrWhiteSpace(a.ClientId)) throw new InvalidOperationException($"Enter your {p.Name} app's Client ID first ({p.Setup})");
        string verifier = B64Url(RandomNumberGenerator.GetBytes(48)), state = B64Url(RandomNumberGenerator.GetBytes(16));
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        string challenge = auth.HexChallenge ? Convert.ToHexString(hash).ToLowerInvariant() : B64Url(hash);
        bool meta = auth.AuthorizeUrl.Contains("facebook.com"), pkce = !meta && !auth.AuthorizeUrl.Contains("linkedin.com");
        var q = new List<(string, string)>
        {
            (auth.ClientIdParam, a.ClientId), ("redirect_uri", Redirect(p)), ("response_type", "code"), ("state", state),
            ("scope", auth.Scopes),
        };
        if (pkce) { q.Add(("code_challenge", challenge)); q.Add(("code_challenge_method", "S256")); }
        if (auth.AuthorizeUrl.Contains("google.com")) { q.Add(("access_type", "offline")); q.Add(("prompt", "consent")); }
        string url = auth.AuthorizeUrl + "?" + string.Join("&", q.Select(x => $"{x.Item1}={Uri.EscapeDataString(x.Item2)}"));
        await ReplaceActiveSignInAsync();
        var listen = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (SignInLock) { activeSignIn = listen; activeSignInStopped = stopped; }
        string code;
        try
        {
            var wait = WaitForCodeAsync(state, listen.Token);
            OpenBrowser(url);
            code = await wait;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("Sign-in was cancelled because Connect was started again.");
        }
        finally
        {
            lock (SignInLock)
            {
                if (activeSignIn == listen) { activeSignIn = null; activeSignInStopped = null; }
            }
            listen.Dispose();
            stopped.TrySetResult();
        }
        // code → tokens
        var form = new List<KeyValuePair<string, string>>
        {
            new("grant_type", "authorization_code"), new("code", code), new("redirect_uri", Redirect(p)),
            new(auth.ClientIdParam, a.ClientId),
        };
        if (!auth.BasicAuthToken && !string.IsNullOrEmpty(a.ClientSecret)) form.Add(new("client_secret", a.ClientSecret));
        if (pkce) form.Add(new("code_verifier", verifier));
        // Meta: GET with the parameters in the query (client_secret is already in the form)
        using var req = new HttpRequestMessage(meta ? HttpMethod.Get : HttpMethod.Post, Http.Url(auth.TokenUrl) + (meta ? "?" + await new FormUrlEncodedContent(form).ReadAsStringAsync(ct) : ""));
        if (!meta) req.Content = new FormUrlEncodedContent(form);
        if (auth.BasicAuthToken && !string.IsNullOrEmpty(a.ClientSecret))
            req.Headers.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{a.ClientId}:{a.ClientSecret}")));
        var tok = await Http.SendJsonAsync(req, ct);
        var t = tok["data"] is JsonObject d && p.Id == "tiktok" ? d : tok;      // (TikTok wraps some responses)
        a.AccessToken = (string?)t["access_token"] ?? throw new Exception($"{p.Name} sign-in didn't return a token: {tok.ToJsonString()}");
        a.RefreshToken = (string?)t["refresh_token"] ?? a.RefreshToken;
        a.Expires = t["expires_in"] is JsonNode e && double.TryParse(e.ToString(), out var secs) ? DateTime.UtcNow.AddSeconds(secs - 60) : null;
        if (meta) await MetaLongLivedAsync(p, a, ct);
        try { await Profile.FetchAsync(p, a, ct); }
        catch (Exception ex)
        {
            // The token is already valid. A profile lookup failure must not throw the connection away.
            if (string.IsNullOrWhiteSpace(a.UserName)) a.UserName = p.Name;
            LogProfileWarning(p.Name, ex);
        }
        Save();
    }

    /// <summary>A valid access token (refreshed when it has expired).</summary>
    public static async Task<string> TokenAsync(PlatformDef p, CancellationToken ct)
    {
        var a = Get(p.Id);
        if (!a.Connected) throw new InvalidOperationException($"Connect {p.Name} first (Publish → Accounts).");
        if (a.Expires is DateTime ex && ex < DateTime.UtcNow && a.RefreshToken != null && p.Auth is { } auth && !auth.AuthorizeUrl.Contains("facebook.com"))
        {
            var form = new List<KeyValuePair<string, string>> { new("grant_type", "refresh_token"), new("refresh_token", a.RefreshToken), new(auth.ClientIdParam, a.ClientId) };
            if (!auth.BasicAuthToken && !string.IsNullOrEmpty(a.ClientSecret)) form.Add(new("client_secret", a.ClientSecret));
            using var req = new HttpRequestMessage(HttpMethod.Post, Http.Url(auth.TokenUrl)) { Content = new FormUrlEncodedContent(form) };
            if (auth.BasicAuthToken && !string.IsNullOrEmpty(a.ClientSecret))
                req.Headers.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{a.ClientId}:{a.ClientSecret}")));
            var tok = await Http.SendJsonAsync(req, ct);
            var t = tok["data"] is JsonObject d && p.Id == "tiktok" ? d : tok;
            a.AccessToken = (string?)t["access_token"] ?? a.AccessToken;
            a.RefreshToken = (string?)t["refresh_token"] ?? a.RefreshToken;
            a.Expires = t["expires_in"] is JsonNode e && double.TryParse(e.ToString(), out var secs) ? DateTime.UtcNow.AddSeconds(secs - 60) : null;
            Save();
        }
        return a.AccessToken!;
    }

    /// <summary>Meta: short-lived user token → long-lived (≈60 days).</summary>
    static async Task MetaLongLivedAsync(PlatformDef p, Account a, CancellationToken ct)
    {
        var url = $"{Http.Url("https://graph.facebook.com/v23.0/oauth/access_token")}?grant_type=fb_exchange_token&client_id={Uri.EscapeDataString(a.ClientId)}" +
                  $"&client_secret={Uri.EscapeDataString(a.ClientSecret)}&fb_exchange_token={Uri.EscapeDataString(a.AccessToken!)}";
        try
        {
            var j = await Http.SendJsonAsync(new HttpRequestMessage(HttpMethod.Get, url), ct);
            if ((string?)j["access_token"] is { } lt) { a.AccessToken = lt; a.Expires = DateTime.UtcNow.AddDays(55); }
        }
        catch { /* keep the short-lived token */ }
    }

    /// <summary>Loopback HTTP listener for the OAuth redirect (IPv4 + IPv6 loopback; no admin rights, no firewall prompt).
    /// A callback with no code, or with a state from an earlier attempt, is ignored and the listener keeps waiting.</summary>
    static async Task<string> WaitForCodeAsync(string state, CancellationToken ct)
    {
        var l4 = StartLoopback(IPAddress.Loopback);
        TcpListener? l6 = null;
        try { l6 = StartLoopback(IPAddress.IPv6Loopback); } catch (SocketException) { }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            while (true)
            {
                var accepts = new List<Task<TcpClient>> { l4.AcceptTcpClientAsync(timeout.Token).AsTask() };
                if (l6 != null) accepts.Add(l6.AcceptTcpClientAsync(timeout.Token).AsTask());
                using var client = await await Task.WhenAny(accepts);
                using var stream = client.GetStream();
                var buf = new byte[8192]; int n = await stream.ReadAsync(buf, timeout.Token);
                string line = Encoding.ASCII.GetString(buf, 0, n).Split("\r\n")[0];            // GET /callback?code=…&state=… HTTP/1.1
                string path = line.Split(' ').ElementAtOrDefault(1) ?? "";
                var qs = System.Web.HttpUtility.ParseQueryString(new Uri("http://x" + path).Query);
                bool callback = path.StartsWith("/callback", StringComparison.Ordinal);
                bool stateMatches = qs["state"] == state;
                bool ok = callback && qs["code"] is { Length: > 0 } && stateMatches;
                bool denied = callback && stateMatches && qs["error"] is { Length: > 0 };
                string msg = ok ? "Connected. You can close this tab and go back to V-Edit."
                    : denied ? WebUtility.HtmlEncode(SignInError(qs["error"], qs["error_description"]))
                    : "This sign-in link is from an earlier attempt. Go back to V-Edit and finish in the newest tab.";
                string html = $"<!doctype html><meta charset=utf-8><title>V-Edit</title><body style=\"font-family:Segoe UI;background:#1f1f1f;color:#ddd;display:grid;place-items:center;height:90vh\"><h2>{msg}</h2>";
                var resp = Encoding.UTF8.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {Encoding.UTF8.GetByteCount(html)}\r\nConnection: close\r\n\r\n{html}");
                await stream.WriteAsync(resp, timeout.Token);
                if (!callback) continue;                                                     // e.g. /favicon.ico
                if (ok) return qs["code"]!;
                if (denied) throw new Exception(SignInError(qs["error"], qs["error_description"]));
                // No code and no error, or a state from an older tab: keep listening until the matching redirect or the timeout.
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException("Sign-in timed out (5 minutes)."); }
        finally { l4.Stop(); l6?.Stop(); }
    }

    static TcpListener StartLoopback(IPAddress address)
    {
        SocketException? last = null;
        for (int i = 0; i < 20; i++)
        {
            var listener = new TcpListener(address, Port);
            try { listener.Start(); return listener; }
            catch (SocketException ex)
            {
                last = ex;
                listener.Stop();
                Thread.Sleep(50);
            }
        }
        throw last ?? new SocketException();
    }

    /// <summary>Records a profile lookup that failed after the token was stored. The connection stays signed in.</summary>
    static void LogProfileWarning(string platform, Exception ex)
    {
        try
        {
            string dir = StoreOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CutPro");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "publish.log"), $"{DateTime.Now:s} {platform} profile lookup failed: {ex.Message}{Environment.NewLine}");
        }
        catch { /* logging must not undo a successful sign-in */ }
    }

    /// <summary>Plain guidance for an OAuth error that belongs to this sign-in attempt.</summary>
    internal static string SignInError(string? error, string? description)
    {
        if (string.Equals(error, "access_denied", StringComparison.OrdinalIgnoreCase))
            return "Add this Google account under Test users in Google Cloud > Audience, then Connect again.";
        if (!string.IsNullOrWhiteSpace(description)) return "Sign-in didn't finish: " + description;
        if (!string.IsNullOrWhiteSpace(error)) return "Sign-in didn't finish: " + error;
        return "Sign-in didn't finish.";
    }
}

/// <summary>Windows DPAPI (CryptProtectData, current user): encrypts the accounts file without a NuGet package.</summary>
static class Dpapi
{
    [StructLayout(LayoutKind.Sequential)] struct Blob { public int Size; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptProtectData(ref Blob input, string? desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptUnprotectData(ref Blob input, IntPtr desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    static byte[] Run(byte[] data, bool protect)
    {
        var inB = new Blob { Size = data.Length, Data = Marshal.AllocHGlobal(Math.Max(1, data.Length)) };
        try
        {
            Marshal.Copy(data, 0, inB.Data, data.Length);
            bool ok = protect ? CryptProtectData(ref inB, "CutPro accounts", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var outB)
                              : CryptUnprotectData(ref inB, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out outB);
            if (!ok) throw new CryptographicException(Marshal.GetLastWin32Error());
            var r = new byte[outB.Size]; Marshal.Copy(outB.Data, r, 0, outB.Size); LocalFree(outB.Data);
            return r;
        }
        finally { Marshal.FreeHGlobal(inB.Data); }
    }
    public static byte[] Protect(byte[] d) => Run(d, true);
    public static byte[] Unprotect(byte[] d) => Run(d, false);
}
