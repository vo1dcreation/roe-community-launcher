using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>Neuere Version: Release-Seite und (falls vorhanden) Download-Paket mit Prüfsummendatei.</summary>
public sealed record UpdateInfo(Version Latest, string Url, string ZipName, string ZipUrl, long ZipSize, string SumsUrl, string SigUrl)
{
    /// <summary>Per Klick nur mit Paket, Prüfsummen und – sobald ein Schlüssel eingebaut ist – Signatur der Prüfsummen.</summary>
    public bool CanInstall => ZipUrl != "" && SumsUrl != "" && (UpdateService.ReleaseKey == "" || SigUrl != "");
}

/// <summary>
/// Prüft über GitHub Releases, ob eine neuere Launcher-Version veröffentlicht ist.
/// Heruntergeladen wird erst nach Bestätigung (UpdateInstaller), und nur Dateien dieses Repositorys.
/// </summary>
public static class UpdateService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 1024 * 1024 };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"ROECommunityLauncher/{Current.ToString(3)}");
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return c;
    }

    /// <summary>
    /// Öffentlicher Schlüssel (ECDSA P-256, SubjectPublicKeyInfo, Base64), mit dem SHA256SUMS.txt jedes Releases signiert ist.
    /// Der private Schlüssel liegt nur beim Herausgeber, nicht auf GitHub: Wer das GitHub-Konto oder die Pipeline übernimmt,
    /// kann damit kein Update an die Spieler verteilen. Signieren: tools/release-signing/signer.html (siehe RELEASE.md).
    /// </summary>
    public const string ReleaseKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEMlPqV8jHswtxEAMJmAxHaB5zZWDLnlro2ynG+YDxvI6fUnJwcuOfvh0c0uqw1I7X/JAnCERZH7gGa21TWTxE+Q==";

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
        if (N(latest) <= N(cur)) return null;

        // Download-Paket und Prüfsummen nur von der Release-Download-Adresse genau dieses Repositorys
        var zipName = $"ROECommunityLauncher-{N(latest).ToString(3)}-windows.zip";
        string zipUrl = "", sumsUrl = "", sigUrl = ""; long zipSize = 0;
        var prefix = $"https://github.com/{repo}/releases/download/";
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var dl = a.TryGetProperty("browser_download_url", out var b) ? b.GetString() ?? "" : "";
                if (!dl.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (name == zipName) { zipUrl = dl; if (a.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var l)) zipSize = l; }
                else if (name == "SHA256SUMS.txt") sumsUrl = dl;
                else if (name == "SHA256SUMS.txt.sig") sigUrl = dl;
            }
        return new UpdateInfo(N(latest), url, zipName, zipUrl, zipSize, sumsUrl, sigUrl);
    }
}
