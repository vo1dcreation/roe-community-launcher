using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Turniere des Spielers über ROE-OS' Launcher-Schnittstelle (LAUNCHER-API.md, „HTTPS API“, 15.12.2026):
/// angemeldete Turniere samt Check-in-Fenster, Einchecken ohne Browser und ein Einmal-Login direkt aufs Turnier.
/// Der Konto-Token geht nur als Authorization-Header per HTTPS an die Domain des gewählten Servers, nie in eine Adresse.
/// Die Regeln (wer wann einchecken darf) entscheidet der Server; der Launcher zeigt nur an, was er sagt.
/// </summary>
public static class TournamentService
{
    private const int MaxBytes = 256 * 1024;
    private static readonly HttpClient Http = new(NetHandler.Create(redirects: false)) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = MaxBytes };

    static TournamentService() => Http.DefaultRequestHeaders.UserAgent.ParseAdd($"ROECommunityLauncher/{UpdateService.Current.ToString(3)}");

    public sealed record Signup(
        long TournamentId, string Name, string State, DateTimeOffset Start, int TeamSize,
        long EntryId, string EntryName, string EntryState,
        DateTimeOffset? Opens, DateTimeOffset? Closes, bool Open, bool CheckedIn, bool CanCheckIn, string Reason, string Role,
        string PageUrl, string IcsUrl);

    public sealed record Result(int NextPoll, List<Signup> Signups);

    /// <summary>Domain des Servers (keine IP-Adresse), sonst null: ohne Domain gibt es keine Webseite und keine Schnittstelle.</summary>
    public static string? Host(string? serverAddress)
    {
        var b = LeaderboardService.Base(serverAddress);
        return b == null ? null : new Uri(b).Host;
    }

    /// <summary>Darf ein Link geöffnet werden? Nur https auf der Domain des Servers oder einer Subdomain davon.</summary>
    public static bool SafeLink(string url, string host) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && (u.Host.Equals(host, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase));

    private static HttpRequestMessage Req(HttpMethod m, string url, string token)
    {
        var r = new HttpRequestMessage(m, url);
        r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return r;
    }

    /// <summary>
    /// Angemeldete Turniere (signed_up) mit Check-in-Stand. null: Schnittstelle nicht da (älterer Server, 404) oder Fehler.
    /// NextPoll: wann wieder fragen (Server-Vorgabe, 60 bis 900 s).
    /// </summary>
    public static async Task<Result?> CheckinsAsync(string host, string token)
    {
        if (!Regex.IsMatch(token, "^[0-9a-fA-F]{64}$")) return null;
        var url = $"https://{host}/api/launcher/v1/checkins";
        ActivityLog.Net($"HTTPS {host} · tournament check-ins");
        using var req = Req(HttpMethod.Get, url, token);
        using var resp = await Http.SendAsync(req);
        if (resp.StatusCode == HttpStatusCode.NotFound) return null;
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}");
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var next = root.TryGetProperty("next_poll", out var np) && np.TryGetInt32(out var n) ? Math.Clamp(n, 60, 900) : 300;
        var list = new List<Signup>();
        if (root.TryGetProperty("signed_up", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var x in arr.EnumerateArray().Take(10))
            {
                if (!x.TryGetProperty("tournament", out var t) || t.ValueKind != JsonValueKind.Object) continue;
                if (!x.TryGetProperty("entry", out var e) || e.ValueKind != JsonValueKind.Object) continue;
                var opens = Time(x, "opens_at");
                var closes = Time(x, "closes_at");
                var now = DateTimeOffset.UtcNow;
                var page = Str(x, "page_url", 400);
                list.Add(new Signup(
                    Long(t, "id"), Str(t, "name", 80), Str(t, "state", 16), Time(t, "start_at") ?? DateTimeOffset.MinValue, (int)Long(t, "team_size"),
                    Long(e, "id"), Str(e, "name", 60), Str(e, "state", 16),
                    opens, closes, opens != null && closes != null && opens <= now && now < closes,
                    Bool(x, "checked_in"), Bool(x, "can_check_in"), Str(x, "check_in_reason", 20), Str(x, "role", 16),
                    SafeLink(page, host) ? page : "", ""));
            }
        return new Result(next, list);
    }

    /// <summary>Ein angekündigtes Turnier aus der öffentlichen Liste (/tournaments?scope=listed: offen, Check-in, läuft).</summary>
    public sealed record Listed(
        long Id, string Name, string Organizer, string State, DateTimeOffset Start, int TeamSize, string Region, int Matches,
        int Entries, int Waiting, int MaxEntries, bool SignupOpen, DateTimeOffset? CheckinOpens, DateTimeOffset? CheckinCloses,
        string Description, string PageUrl, string IcsUrl)
    {
        public IReadOnlyList<string> Winners { get; init; } = [];
    }

    /// <summary>Kommende und laufende Turniere des Servers, nach Start sortiert. null: nicht abrufbar.</summary>
    public static async Task<List<Listed>?> ListedAsync(string host)
    {
        try
        {
            ActivityLog.Net($"HTTPS {host} · public API tournaments");
            var text = await Http.GetStringAsync($"https://{host}/api/public/v1/tournaments?scope=listed");
            using var doc = JsonDocument.Parse(text);
            var list = new List<Listed>();
            if (doc.RootElement.TryGetProperty("tournaments", out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var t in arr.EnumerateArray().Take(30))
                {
                    var state = Str(t, "state", 16);
                    if (state is not ("open" or "checkin" or "running")) continue;
                    list.Add(ParseListed(t, host));
                }
            return list.OrderBy(x => x.Start).ToList();
        }
        catch (Exception ex) { Log.Write("tournaments list: " + ex.Message); return null; }
    }

    /// <summary>Zuletzt beendete Turniere (Start höchstens 30 Tage her), neueste zuerst, höchstens 3. null: nicht abrufbar.</summary>
    public static async Task<List<Listed>?> FinishedAsync(string host)
    {
        try
        {
            ActivityLog.Net($"HTTPS {host} · public API tournaments (finished)");
            var text = await Http.GetStringAsync($"https://{host}/api/public/v1/tournaments");
            using var doc = JsonDocument.Parse(text);
            var list = new List<Listed>();
            if (doc.RootElement.TryGetProperty("tournaments", out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var t in arr.EnumerateArray())
                    try { list.Add(ParseListed(t, host)); }
                    catch (Exception ex) { Log.Write("tournaments finished, entry skipped: " + ex.Message); }   // ein kaputter Eintrag darf nicht alle verstecken
            var since = DateTimeOffset.UtcNow.AddDays(-30);
            return list.Where(x => !x.State.StartsWith("cancel", StringComparison.Ordinal) && x.State is not ("open" or "checkin" or "running")
                                   && (Regex.IsMatch(x.State, "^(finished|done|ended|closed|complete)") || x.Winners.Count > 0)
                                   && x.Start > since)
                       .OrderByDescending(x => x.Start).Take(3).ToList();
        }
        catch (Exception ex) { Log.Write("tournaments finished: " + ex.Message); return null; }
    }

    private static Listed ParseListed(JsonElement t, string host)
    {
        string Link(string k) { var u = Str(t, k, 400); if (u.StartsWith('/')) u = $"https://{host}{u}"; return SafeLink(u, host) ? u : ""; }
        DateTimeOffset? opens = null, closes = null;
        if (t.TryGetProperty("checkin", out var ci) && ci.ValueKind == JsonValueKind.Object) { opens = Time(ci, "opens_at"); closes = Time(ci, "closes_at"); }
        var matches = t.TryGetProperty("plan", out var plan) && plan.ValueKind == JsonValueKind.Object ? (int)Long(plan, "matches") : 0;
        var winners = new List<string>();
        if (t.TryGetProperty("winners", out var won) && won.ValueKind == JsonValueKind.Array)
            foreach (var w in won.EnumerateArray().Take(8))
            {
                var winner = "";
                if (w.ValueKind == JsonValueKind.String) winner = Clean(w.GetString(), 80);
                else if (w.ValueKind == JsonValueKind.Object)
                {
                    var tag = Str(w, "tag", 12);
                    winner = string.Join(" ", new[] { tag != "" ? $"[{tag}]" : "", Str(w, "name", 60) }.Where(x => x != ""));
                }
                if (winner != "") winners.Add(winner);
            }
        return new Listed(Long(t, "id"), Str(t, "name", 80), Str(t, "organizer", 40), Str(t, "state", 16), Time(t, "start_at") ?? DateTimeOffset.MinValue,
            (int)Long(t, "team_size"), Str(t, "region", 8), matches, (int)Long(t, "entries"), (int)Long(t, "waiting"), (int)Long(t, "max_entries"),
            Bool(t, "signup_open"), opens, closes, Str(t, "description", 600), Link("page_url"), Link("ics_url")) { Winners = winners };
    }

    /// <summary>Einchecken. (true, "") oder (false, Grund): "closed" (nicht offen), "out" (nicht mehr dabei), "denied", "error".</summary>
    public static async Task<(bool Ok, string Error)> CheckInAsync(string host, string token, long entryId)
    {
        var url = $"https://{host}/api/launcher/v1/checkins/{entryId}/checkin";
        ActivityLog.Net($"HTTPS {host} · tournament check-in (entry {entryId})");
        using var req = Req(HttpMethod.Post, url, token);
        req.Content = new ByteArrayContent([]);
        try
        {
            using var resp = await Http.SendAsync(req);
            if (resp.IsSuccessStatusCode) return (true, "");
            var body = await resp.Content.ReadAsStringAsync();
            return ((int)resp.StatusCode) switch
            {
                409 when body.Contains("not in the tournament", StringComparison.OrdinalIgnoreCase) => (false, "out"),
                409 => (false, "closed"),
                403 or 404 => (false, "denied"),
                _ => (false, "error")
            };
        }
        catch (Exception ex) { Log.Write("tournament check-in: " + ex.Message); return (false, "error"); }
    }

    /// <summary>Einmal-Login (60 s) direkt auf ein Turnier. Nur bei Klick abrufen und sofort öffnen, nie speichern.</summary>
    public static async Task<string?> LoginLinkAsync(string host, string token, long tournamentId)
    {
        var url = $"https://{host}/api/launcher/v1/login-link";
        ActivityLog.Net($"HTTPS {host} · login link (tournament {tournamentId})");
        using var req = Req(HttpMethod.Post, url, token);
        req.Content = new StringContent(JsonSerializer.Serialize(new { tournament = tournamentId }), Encoding.UTF8, "application/json");
        using var resp = await Http.SendAsync(req);
        if (!resp.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var link = Str(doc.RootElement, "url", 1000);
        return SafeLink(link, host) ? link : null;
    }

    private static string Str(JsonElement e, string k, int max) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? Clean(v.GetString(), max) : "";
    private static string Clean(string? s, int max) => new((s ?? "").Where(c => c == '\n' || !char.IsControl(c)).Take(max).ToArray());
    private static long Long(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;
    private static bool Bool(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
    private static DateTimeOffset? Time(JsonElement e, string k) => Long(e, k) is var s && s > 0 ? DateTimeOffset.FromUnixTimeSeconds(s) : null;
}
