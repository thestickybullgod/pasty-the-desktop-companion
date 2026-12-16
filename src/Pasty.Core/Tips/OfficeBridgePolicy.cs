using System.Text.Json;

namespace Pasty.Core.Tips;

/// <summary>
/// What the local Office bridge accepts, without any networking types, so the policy can be read and
/// tested on its own: the add-in's origin only, a tiny body, and only ids from <see cref="WordSignals.All"/> and <see cref="ExcelSignals.All"/>.
/// </summary>
public static class OfficeBridgePolicy
{
    public const int MaxBody = 1024;

    /// <summary>
    /// Ports Pasty tries in order; the add-in tries the same list. Kept below 32768 because Windows
    /// (49152+) and Linux (32768+) hand out higher ports to outgoing connections, which can hold a
    /// fixed port there at random.
    /// </summary>
    public static readonly IReadOnlyList<int> Ports = [29817, 29818, 29819];

    /// <summary>Where the add-in is served from: GitHub Pages, plus Office's local dev server for development.</summary>
    public static readonly IReadOnlySet<string> AllowedOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "https://thestickybullgod.github.io",
        "https://localhost:3000",
    };

    /// <summary>
    /// New every time Pasty starts. The add-ins see it in the ping answer, and when it changes they send their
    /// labels again straight away instead of waiting for the next resend.
    /// </summary>
    public static readonly string Instance = Guid.NewGuid().ToString("N")[..12];

    /// <summary>The ping answer: that this is Pasty, and which run of it.</summary>
    public static string PingBody => $$"""{"pasty":true,"instance":"{{Instance}}"}""";

    /// <summary>The whole policy, without HttpListener types, so it can be reasoned about (and tested) on its own.</summary>
    public static (int Status, string? Signal, List<(string, string)> Headers) Decide(
        string method, string path, string? origin, long contentLength, Func<string?> readBody)
    {
        var headers = new List<(string, string)>();
        if (origin is null || !AllowedOrigins.Contains(origin)) return (403, null, headers);

        headers.Add(("Access-Control-Allow-Origin", origin));
        headers.Add(("Vary", "Origin"));

        switch (method, path)
        {
            case ("OPTIONS", "/office/signal" or "/office/ping"):
                headers.Add(("Access-Control-Allow-Methods", "GET, POST"));
                headers.Add(("Access-Control-Allow-Headers", "Content-Type"));
                // Chromium's Private Network Access: an HTTPS page may reach localhost only if we say so.
                headers.Add(("Access-Control-Allow-Private-Network", "true"));
                headers.Add(("Access-Control-Max-Age", "600"));
                return (204, null, headers);

            case ("GET", "/office/ping"):
                return (200, null, headers);

            case ("POST", "/office/signal"):
                if (contentLength > MaxBody) return (413, null, headers);
                var body = readBody();
                if (body is null) return (400, null, headers);
                try
                {
                    using var json = JsonDocument.Parse(body);
                    if (json.RootElement.ValueKind != JsonValueKind.Object) return (400, null, headers);
                    if (!json.RootElement.TryGetProperty("signal", out var signalValue) || signalValue.ValueKind != JsonValueKind.String)
                        return (400, null, headers);
                    var signal = signalValue.GetString();
                    if (!OfficeSignals.IsAllowed(signal)) return (400, null, headers);

                    // Check for optional "gone" boolean; prefix signal with "-" if gone is true.
                    var gone = json.RootElement.TryGetProperty("gone", out var goneValue)
                        && goneValue.ValueKind == JsonValueKind.True;
                    if (gone) signal = "-" + signal;

                    return (204, signal, headers);
                }
                catch (JsonException)
                {
                    return (400, null, headers);
                }

            default:
                return (404, null, headers);
        }
    }

}
