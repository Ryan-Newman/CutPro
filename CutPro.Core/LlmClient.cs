using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace CutPro;

/// <summary>Where an optional Shorts LLM call goes. Nothing is sent unless the user opts in.</summary>
public sealed class LlmSettings
{
    public bool Enabled { get; set; }
    /// <summary>local = Ollama / llama.cpp OpenAI-compatible server on this PC; cloud = the user's own API key.</summary>
    public string Mode { get; set; } = "local";
    public string Endpoint { get; set; } = "http://127.0.0.1:11434/v1";
    public string Model { get; set; } = "llama3.2";
    public string ApiKey { get; set; } = "";

    public string ResolvedEndpoint =>
        string.IsNullOrWhiteSpace(Endpoint)
            ? (Mode == "cloud" ? "https://api.openai.com/v1" : "http://127.0.0.1:11434/v1")
            : Endpoint.Trim().TrimEnd('/');
}

/// <summary>OpenAI-compatible chat completions (Ollama, llama.cpp server, or the user's cloud key). No model is downloaded.</summary>
public static class LlmClient
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };

    public static async Task<string> CompleteAsync(LlmSettings s, string prompt, CancellationToken ct)
    {
        if (!s.Enabled) throw new InvalidOperationException("The language model is off.");
        string url = s.ResolvedEndpoint + "/chat/completions";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        if (!string.IsNullOrWhiteSpace(s.ApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.ApiKey.Trim());
        var body = new
        {
            model = string.IsNullOrWhiteSpace(s.Model) ? "llama3.2" : s.Model.Trim(),
            temperature = 0.2,
            messages = new object[]
            {
                new { role = "system", content = "You return only JSON for short-form clip picking. No markdown." },
                new { role = "user", content = prompt },
            },
        };
        req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var res = await Http.SendAsync(req, ct).ConfigureAwait(false);
        string text = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
            throw new InvalidOperationException($"Language model HTTP {(int)res.StatusCode}: {TrimErr(text)}");
        return ReadContent(text);
    }

    public static string ReadContent(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("choices", out var ch) && ch.ValueKind == JsonValueKind.Array && ch.GetArrayLength() > 0)
        {
            var msg = ch[0].GetProperty("message");
            if (msg.TryGetProperty("content", out var c)) return c.GetString() ?? "";
        }
        if (root.TryGetProperty("message", out var m) && m.TryGetProperty("content", out var mc)) return mc.GetString() ?? "";
        return json;
    }

    static string TrimErr(string t) => t.Length <= 240 ? t : t[..240];

    public static int SelfCheck(Action<string, bool, string> check)
    {
        int fail = 0;
        void C(string n, bool ok, string d = "") { check(n, ok, d); if (!ok) fail++; }
        var local = new LlmSettings { Mode = "local", Endpoint = "" };
        C("LlmClient local default is loopback Ollama", local.ResolvedEndpoint == "http://127.0.0.1:11434/v1");
        var cloud = new LlmSettings { Mode = "cloud", Endpoint = "" };
        C("LlmClient cloud default is the user's OpenAI-compatible host", cloud.ResolvedEndpoint.StartsWith("https://"));
        C("LlmClient stays off until opted in", new LlmSettings().Enabled == false);
        string content = ReadContent("{\"choices\":[{\"message\":{\"content\":\"{\\\"clips\\\":[]}\"}}]}");
        C("LlmClient reads chat completion content", content.Contains("clips"));
        return fail;
    }
}
