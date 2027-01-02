using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace CutPro;

/// <summary>One connected social account on the phone. Tokens stay in app storage.</summary>
public sealed class MobileAccount
{
    public string Platform { get; set; } = "";
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public string? AccessToken { get; set; }
    public string? RefreshToken { get; set; }
    public string UserName { get; set; } = "";
    public Dictionary<string, string> Extra { get; set; } = new();
    public bool Connected => !string.IsNullOrEmpty(AccessToken);
}

/// <summary>
/// Phone posting for YouTube Shorts, TikTok, Instagram Reels and Facebook Pages.
/// Same OAuth authorization-code + PKCE flow and the same upload endpoints as the desktop publishers.
/// </summary>
public static class MobilePublish
{
    public static string? MockBase;
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(10) };

    public static readonly string[] PlatformIds = { "youtube", "tiktok", "instagram", "facebook" };

    public static string PlatformName(string id) => id switch
    {
        "youtube" => "YouTube Shorts",
        "tiktok" => "TikTok",
        "instagram" => "Instagram Reels",
        "facebook" => "Facebook Page",
        _ => id,
    };

    public static string AuthorizeUrl(string platform, string clientId, string redirect, string challenge, string state)
    {
        return platform switch
        {
            "youtube" => "https://accounts.google.com/o/oauth2/v2/auth?" + Q(
                ("client_id", clientId), ("redirect_uri", redirect), ("response_type", "code"), ("state", state),
                ("scope", "https://www.googleapis.com/auth/youtube.upload https://www.googleapis.com/auth/youtube"),
                ("code_challenge", challenge), ("code_challenge_method", "S256"),
                ("access_type", "offline"), ("prompt", "consent")),
            "tiktok" => "https://www.tiktok.com/v2/auth/authorize/?" + Q(
                ("client_key", clientId), ("redirect_uri", redirect), ("response_type", "code"), ("state", state),
                ("scope", "user.info.basic,video.publish"),
                ("code_challenge", Hex(challenge)), ("code_challenge_method", "S256")),
            "instagram" => "https://www.facebook.com/v23.0/dialog/oauth?" + Q(
                ("client_id", clientId), ("redirect_uri", redirect), ("response_type", "code"), ("state", state),
                ("scope", "instagram_basic,instagram_content_publish,pages_show_list,pages_read_engagement,business_management")),
            "facebook" => "https://www.facebook.com/v23.0/dialog/oauth?" + Q(
                ("client_id", clientId), ("redirect_uri", redirect), ("response_type", "code"), ("state", state),
                ("scope", "pages_show_list,pages_read_engagement,pages_manage_posts,business_management")),
            _ => throw new ArgumentException(platform),
        };
    }

    public static (string Verifier, string Challenge) Pkce()
    {
        string verifier = B64(RandomNumberGenerator.GetBytes(48));
        string challenge = B64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        return (verifier, challenge);
    }

    public static async Task<MobileAccount> ExchangeAsync(MobileAccount account, string code, string redirect, string verifier, CancellationToken ct)
    {
        string platform = account.Platform;
        var form = new List<KeyValuePair<string, string>>
        {
            new("grant_type", "authorization_code"),
            new("code", code),
            new("redirect_uri", redirect),
            new(platform == "tiktok" ? "client_key" : "client_id", account.ClientId),
        };
        if (!string.IsNullOrEmpty(account.ClientSecret)) form.Add(new("client_secret", account.ClientSecret));
        if (platform is "youtube" or "tiktok") form.Add(new("code_verifier", verifier));
        bool meta = platform is "instagram" or "facebook";
        string tokenUrl = platform switch
        {
            "youtube" => "https://oauth2.googleapis.com/token",
            "tiktok" => "https://open.tiktokapis.com/v2/oauth/token/",
            _ => "https://graph.facebook.com/v23.0/oauth/access_token",
        };
        using var req = new HttpRequestMessage(meta ? HttpMethod.Get : HttpMethod.Post, Url(tokenUrl) + (meta ? "?" + await new FormUrlEncodedContent(form).ReadAsStringAsync(ct) : ""));
        if (!meta) req.Content = new FormUrlEncodedContent(form);
        var tok = await SendJson(req, ct);
        var body = tok["data"] is JsonObject d && platform == "tiktok" ? d : tok;
        account.AccessToken = (string?)body["access_token"] ?? throw new InvalidOperationException(PlatformName(platform) + " sign-in did not return a token.");
        account.RefreshToken = (string?)body["refresh_token"] ?? account.RefreshToken;
        await FetchProfileAsync(account, ct);
        return account;
    }

    public static async Task FetchProfileAsync(MobileAccount account, CancellationToken ct)
    {
        string t = account.AccessToken ?? throw new InvalidOperationException("Not signed in.");
        switch (account.Platform)
        {
            case "youtube":
            {
                var j = await SendJson(Req(HttpMethod.Get, "https://www.googleapis.com/youtube/v3/channels?part=snippet&mine=true", t), ct);
                var ch = j["items"]?.AsArray().FirstOrDefault();
                account.UserName = (string?)ch?["snippet"]?["title"] ?? "YouTube channel";
                break;
            }
            case "tiktok":
            {
                var j = await SendJson(Req(HttpMethod.Get, "https://open.tiktokapis.com/v2/user/info/?fields=open_id,display_name,username", t), ct);
                account.UserName = (string?)j["data"]?["user"]?["display_name"] ?? "TikTok account";
                if ((string?)j["data"]?["user"]?["username"] is { } un) account.Extra["username"] = un;
                break;
            }
            default:
            {
                var pages = await SendJson(Req(HttpMethod.Get, "https://graph.facebook.com/v23.0/me/accounts?fields=id,name,access_token,instagram_business_account{id,username}&access_token=" + Uri.EscapeDataString(t)), ct);
                var list = pages["data"]?.AsArray() ?? new JsonArray();
                var first = list.FirstOrDefault();
                if (account.Platform == "facebook")
                {
                    account.UserName = (string?)first?["name"] ?? "Facebook Page";
                    if ((string?)first?["id"] is { } pid) account.Extra["page"] = pid;
                    if ((string?)first?["access_token"] is { } ptok) account.Extra["pageToken"] = ptok;
                }
                else
                {
                    var ig = list.Select(x => x?["instagram_business_account"]).FirstOrDefault(x => x != null);
                    account.UserName = ig == null ? "Instagram" : "@" + ((string?)ig["username"] ?? "instagram");
                    if ((string?)ig?["id"] is { } igid) account.Extra["igUserId"] = igid;
                }
                break;
            }
        }
    }

    public static async Task<string> UploadAsync(MobileAccount account, string file, string caption, string title, IProgress<double>? progress, CancellationToken ct)
    {
        if (!account.Connected) throw new InvalidOperationException("Connect " + PlatformName(account.Platform) + " first.");
        if (!File.Exists(file)) throw new FileNotFoundException("Export the Short before posting.", file);
        return account.Platform switch
        {
            "youtube" => await YouTube(account, file, title, caption, progress, ct),
            "tiktok" => await TikTok(account, file, caption, progress, ct),
            "instagram" => await Instagram(account, file, caption, progress, ct),
            "facebook" => await Facebook(account, file, caption, progress, ct),
            _ => throw new NotSupportedException(account.Platform),
        };
    }

    static async Task<string> YouTube(MobileAccount a, string file, string title, string caption, IProgress<double>? progress, CancellationToken ct)
    {
        long size = new FileInfo(file).Length;
        var snippet = new JsonObject { ["title"] = title, ["description"] = caption, ["categoryId"] = "29" };
        var status = new JsonObject { ["privacyStatus"] = "private", ["selfDeclaredMadeForKids"] = false };
        var init = Req(HttpMethod.Post, "https://www.googleapis.com/upload/youtube/v3/videos?uploadType=resumable&part=snippet,status", a.AccessToken,
            new JsonObject { ["snippet"] = snippet, ["status"] = status });
        init.Headers.Add("X-Upload-Content-Length", size.ToString(CultureInfo.InvariantCulture));
        init.Headers.Add("X-Upload-Content-Type", "video/mp4");
        string session;
        using (var r = await Client.SendAsync(init, ct))
        {
            if (!r.IsSuccessStatusCode) throw new InvalidOperationException("YouTube upload could not start.");
            session = r.Headers.Location?.ToString() ?? throw new InvalidOperationException("YouTube didn't return an upload address.");
        }
        var put = new HttpRequestMessage(HttpMethod.Put, Url(session)) { Content = new ByteArrayContent(await File.ReadAllBytesAsync(file, ct)) };
        put.Headers.Authorization = new AuthenticationHeaderValue("Bearer", a.AccessToken);
        put.Content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        put.Content.Headers.ContentRange = new ContentRangeHeaderValue(0, size - 1, size);
        var done = await SendJson(put, ct);
        progress?.Report(1);
        string id = (string?)done["id"] ?? throw new InvalidOperationException("YouTube didn't return the video id.");
        return "https://youtu.be/" + id;
    }

    static async Task<string> TikTok(MobileAccount a, string file, string caption, IProgress<double>? progress, CancellationToken ct)
    {
        var creator = await SendJson(Req(HttpMethod.Post, "https://open.tiktokapis.com/v2/post/publish/creator_info/query/", a.AccessToken, new JsonObject()), ct);
        TikTokCheck(creator);
        long size = new FileInfo(file).Length;
        var init = await SendJson(Req(HttpMethod.Post, "https://open.tiktokapis.com/v2/post/publish/video/init/", a.AccessToken, new JsonObject
        {
            ["post_info"] = new JsonObject { ["title"] = caption, ["privacy_level"] = "SELF_ONLY", ["disable_comment"] = false, ["disable_duet"] = false, ["disable_stitch"] = false },
            ["source_info"] = new JsonObject { ["source"] = "FILE_UPLOAD", ["video_size"] = size, ["chunk_size"] = size, ["total_chunk_count"] = 1 },
        }), ct);
        TikTokCheck(init);
        string publishId = (string)init["data"]!["publish_id"]!;
        string uploadUrl = (string)init["data"]!["upload_url"]!;
        var put = new HttpRequestMessage(HttpMethod.Put, Url(uploadUrl)) { Content = new ByteArrayContent(await File.ReadAllBytesAsync(file, ct)) };
        put.Content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        put.Content.Headers.ContentRange = new ContentRangeHeaderValue(0, size - 1, size);
        using (var res = await Client.SendAsync(put, ct))
            if (!res.IsSuccessStatusCode) throw new InvalidOperationException("TikTok upload failed.");
        progress?.Report(0.9);
        for (int k = 0; k < 40; k++)
        {
            var st = await SendJson(Req(HttpMethod.Post, "https://open.tiktokapis.com/v2/post/publish/status/fetch/", a.AccessToken, new JsonObject { ["publish_id"] = publishId }), ct);
            TikTokCheck(st);
            string s = (string?)st["data"]?["status"] ?? "";
            if (s == "FAILED") throw new InvalidOperationException("TikTok couldn't publish the video.");
            if (s is "PUBLISH_COMPLETE" or "SEND_TO_USER_INBOX")
            {
                progress?.Report(1);
                return "Posted to TikTok";
            }
            await Task.Delay(MockBase != null ? 20 : 1500, ct);
        }
        return "Uploaded to TikTok — still processing";
    }

    static async Task<string> Instagram(MobileAccount a, string file, string caption, IProgress<double>? progress, CancellationToken ct)
    {
        string ig = a.Extra.GetValueOrDefault("igUserId") ?? throw new InvalidOperationException("Reconnect Instagram.");
        string token = a.AccessToken!;
        long size = new FileInfo(file).Length;
        var c = await SendJson(Req(HttpMethod.Post, $"https://graph.facebook.com/v23.0/{ig}/media?media_type=REELS&upload_type=resumable&caption={Uri.EscapeDataString(caption)}&share_to_feed=true&access_token={Uri.EscapeDataString(token)}"), ct);
        string container = (string?)c["id"] ?? throw new InvalidOperationException("Instagram didn't create the upload.");
        await RUpload($"https://rupload.facebook.com/ig-api-upload/v23.0/{container}", token, file, size, ct);
        progress?.Report(0.85);
        var pub = await SendJson(Req(HttpMethod.Post, $"https://graph.facebook.com/v23.0/{ig}/media_publish?creation_id={container}&access_token={Uri.EscapeDataString(token)}"), ct);
        string mediaId = (string?)pub["id"] ?? throw new InvalidOperationException("Instagram didn't publish the Reel.");
        progress?.Report(1);
        return "https://www.instagram.com/reel/" + mediaId;
    }

    static async Task<string> Facebook(MobileAccount a, string file, string caption, IProgress<double>? progress, CancellationToken ct)
    {
        string page = a.Extra.GetValueOrDefault("page") ?? throw new InvalidOperationException("Pick a Facebook Page.");
        string ptok = a.Extra.GetValueOrDefault("pageToken") ?? a.AccessToken!;
        long size = new FileInfo(file).Length;
        var s = await SendJson(Req(HttpMethod.Post, $"https://graph.facebook.com/v23.0/{page}/video_reels?upload_phase=start&access_token={Uri.EscapeDataString(ptok)}"), ct);
        string vid = (string?)s["video_id"] ?? throw new InvalidOperationException("Facebook didn't start the Reel upload.");
        await RUpload($"https://rupload.facebook.com/video-upload/v23.0/{vid}", ptok, file, size, ct);
        var fin = await SendJson(Req(HttpMethod.Post, $"https://graph.facebook.com/v23.0/{page}/video_reels?upload_phase=finish&video_id={vid}&video_state=PUBLISHED&description={Uri.EscapeDataString(caption)}&access_token={Uri.EscapeDataString(ptok)}"), ct);
        if (fin["success"] is JsonNode ok && ok.ToString() is not ("true" or "True"))
            throw new InvalidOperationException("Facebook didn't publish the Reel.");
        progress?.Report(1);
        return "https://www.facebook.com/reel/" + vid;
    }

    static async Task RUpload(string url, string token, string file, long size, CancellationToken ct)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, Url(url)) { Content = new ByteArrayContent(await File.ReadAllBytesAsync(file, ct)) };
        req.Headers.Authorization = new AuthenticationHeaderValue("OAuth", token);
        req.Headers.Add("offset", "0");
        req.Headers.Add("file_size", size.ToString(CultureInfo.InvariantCulture));
        using var res = await Client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException("The video upload was interrupted.");
    }

    static void TikTokCheck(JsonObject j)
    {
        var code = (string?)j["error"]?["code"];
        if (code != null && code != "ok") throw new InvalidOperationException("TikTok: " + code);
    }

    static HttpRequestMessage Req(HttpMethod method, string url, string? token = null, JsonObject? json = null)
    {
        var req = new HttpRequestMessage(method, Url(url));
        if (token != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (json != null) req.Content = new StringContent(json.ToJsonString(), Encoding.UTF8, "application/json");
        return req;
    }

    static async Task<JsonObject> SendJson(HttpRequestMessage req, CancellationToken ct)
    {
        using var res = await Client.SendAsync(req, ct);
        string body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"Upload failed ({(int)res.StatusCode}).");
        return string.IsNullOrWhiteSpace(body) ? new JsonObject() : JsonNode.Parse(body) as JsonObject ?? new JsonObject();
    }

    public static string Url(string url)
    {
        if (MockBase == null) return url;
        var u = new Uri(url);
        return MockBase.TrimEnd('/') + u.PathAndQuery;
    }

    static string Q(params (string k, string v)[] parts) =>
        string.Join("&", parts.Select(p => p.k + "=" + Uri.EscapeDataString(p.v)));

    static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    static string Hex(string challenge) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(challenge))).ToLowerInvariant();

    /// <summary>Starts a local stand-in for the four upload APIs and posts one file to each.</summary>
    public static async Task<int> SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var (verifier, challenge) = Pkce();
        C("pkce verifier", verifier.Length > 20 && challenge.Length > 20);
        string yt = AuthorizeUrl("youtube", "cid", "vedit://oauth", challenge, "st");
        C("youtube authorize uses pkce", yt.Contains("code_challenge=") && yt.Contains("youtube.upload"));
        C("tiktok authorize uses client_key", AuthorizeUrl("tiktok", "ck", "vedit://oauth", challenge, "st").Contains("client_key=ck"));
        C("instagram authorize", AuthorizeUrl("instagram", "app", "vedit://oauth", challenge, "st").Contains("instagram_content_publish"));
        C("facebook authorize", AuthorizeUrl("facebook", "app", "vedit://oauth", challenge, "st").Contains("pages_manage_posts"));

        string dir = Path.Combine(Path.GetTempPath(), "vedit-publish-test");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "short.mp4");
        await File.WriteAllBytesAsync(file, new byte[2048]);
        var listener = new HttpListener();
        int port = 18765;
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        MockBase = $"http://127.0.0.1:{port}";
        var seen = new HashSet<string>();
        var pump = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync(); }
                catch { break; }
                string path = ctx.Request.Url?.AbsolutePath ?? "";
                seen.Add(ctx.Request.HttpMethod + " " + path);
                string json = "{}";
                if (path.Contains("/upload/youtube/"))
                {
                    ctx.Response.AddHeader("Location", MockBase + "/upload-session/yt");
                    json = "{}";
                }
                else if (path.StartsWith("/upload-session/")) json = "{\"id\":\"yt123\"}";
                else if (path.Contains("creator_info")) json = "{\"error\":{\"code\":\"ok\"}}";
                else if (path.Contains("/video/init")) json = "{\"error\":{\"code\":\"ok\"},\"data\":{\"publish_id\":\"p1\",\"upload_url\":\"" + MockBase + "/tiktok-put\"}}";
                else if (path.Contains("status/fetch")) json = "{\"error\":{\"code\":\"ok\"},\"data\":{\"status\":\"PUBLISH_COMPLETE\"}}";
                else if (path.Contains("/media_publish")) json = "{\"id\":\"ig99\"}";
                else if (path.Contains("/media")) json = "{\"id\":\"container1\"}";
                else if (path.Contains("video_reels") && path.Contains("start") || (ctx.Request.Url?.Query.Contains("upload_phase=start") ?? false)) json = "{\"video_id\":\"fb1\"}";
                else if (ctx.Request.Url?.Query.Contains("upload_phase=finish") ?? false) json = "{\"success\":true}";
                else if (path.Contains("channels")) json = "{\"items\":[{\"snippet\":{\"title\":\"Brother Newman\"}}]}";
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.OutputStream.WriteAsync(bytes);
                ctx.Response.Close();
            }
        });
        try
        {
            foreach (var id in PlatformIds)
            {
                var acct = new MobileAccount { Platform = id, AccessToken = "tok", UserName = "test" };
                if (id == "instagram") acct.Extra["igUserId"] = "ig1";
                if (id == "facebook") { acct.Extra["page"] = "page1"; acct.Extra["pageToken"] = "pt"; }
                string link = await UploadAsync(acct, file, "When the storm doesn't stop #sermon", "When the storm doesn't stop", null, CancellationToken.None);
                C(id + " upload returns a link", link.Length > 4, link);
            }
            C("youtube resumable session", seen.Any(s => s.Contains("/upload/youtube/")));
            C("tiktok init", seen.Any(s => s.Contains("/video/init")));
            C("instagram container", seen.Any(s => s.Contains("/media")));
            C("facebook reel start", seen.Any(s => s.Contains("video_reels")));
        }
        catch (Exception ex)
        {
            C("publish mock", false, ex.Message);
        }
        finally
        {
            MockBase = null;
            listener.Stop();
            listener.Close();
            try { await pump; } catch { }
        }
        return fail;
    }
}
