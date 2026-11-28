using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

public sealed record UpdateInfo(Version Latest, string Url);

/// <summary>
/// Prüft über GitHub Releases, ob eine neuere Launcher-Version veröffentlicht ist.
/// Es wird nichts heruntergeladen oder ausgeführt: Der Launcher zeigt nur einen Hinweis mit Link zur Release-Seite.
/// </summary>
public static class UpdateService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 1024 * 1024 };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"ROECommunityLauncher/{Current.ToString(3)}");
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return c;
    }

    public static Version Current => typeof(UpdateService).Assembly.GetName().Version ?? new Version(0, 0, 0);

    public static bool Configured(string repo) => Regex.IsMatch(repo ?? "", @"^[A-Za-z0-9-]{1,39}/[A-Za-z0-9._-]{1,100}$");

    /// <summary>Neuere Version oder null. Wirft bei Netzwerk- oder Formatfehlern.</summary>
    public static async Task<UpdateInfo?> CheckAsync(string repo, CancellationToken ct = default)
    {
        if (!Configured(repo)) return null;
        ActivityLog.Net($"HTTPS api.github.com · latest release of {repo}");
        using var resp = await Http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest", ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // noch kein Release
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        if (root.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) return null;
        if (root.TryGetProperty("prerelease", out var p) && p.ValueKind == JsonValueKind.True) return null;

        var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest)) return null;
        var url = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
        // Nur Links auf die Release-Seite genau dieses Repositorys
        if (!url.StartsWith($"https://github.com/{repo}/releases/", StringComparison.OrdinalIgnoreCase))
            url = $"https://github.com/{repo}/releases/latest";

        var cur = Current;
        static Version N(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
        return N(latest) > N(cur) ? new UpdateInfo(N(latest), url) : null;
    }
}
