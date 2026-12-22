using System.Net.Http;
using System.Text;
using System.Text.Json;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

public sealed record SolRow(int Rank, string Name, long Ms, int Moves, bool Me);
public sealed record SolBoard(List<SolRow> Rows, int Total, SolRow? Me);
public sealed record SolSubmit(bool Ok, string Error, int Rank, int Total, long Best);

/// <summary>
/// Solitär über die Support-Seite (api/solitaire.php): Tages-Mischung, Tages-Bestenliste, eigene Zeit einreichen
/// (die Seite spielt die Züge nach) und „spielt gerade Solitär“. Gesendet werden Servername, Spielername, der
/// Fingerabdruck der Avatare (wie bei Roadmap und Avataren), Zeit, Züge und Punkte. Der Kontoschlüssel bleibt auf dem PC.
/// </summary>
public static class SolitaireService
{
    private static readonly HttpClient Http = new(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(10) };

    static SolitaireService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("ROECommunityLauncher/" + UpdateService.Current.ToString(3));
        Http.DefaultRequestHeaders.Add("X-RoE-Launcher", UpdateService.Current.ToString(3));
    }

    private static async Task<JsonElement?> PostAsync(string supportUrl, string what, Dictionary<string, object?> body)
    {
        if (!ReportService.Community(supportUrl)) return null;
        // Abmelden (playing/away = false) und die vom Spieler geöffnete Bestenliste gehen immer raus
        var background = what == "friends" || (what == "status" && body.GetValueOrDefault("playing") is true) || (what == "away" && body.GetValueOrDefault("away") is true)
            || (what == "board" && body.GetValueOrDefault("timer") is true);
        body.Remove("timer");
        if (background && SupportGate.Closed) return null;
        var url = supportUrl.TrimEnd('/') + "/api/solitaire.php";
        ActivityLog.Net($"HTTPS {new Uri(url).Host} · solitaire {what}");
        try
        {
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var resp = await SupportGate.TrackAsync(() => Http.PostAsync(url, content));
            var text = await resp.Content.ReadAsStringAsync();
            if (text.Length > 256 * 1024) return null;
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }
        catch (Exception ex) { Log.Write("solitaire: " + ex.Message); return null; }
    }

    private static Dictionary<string, object?> Body(string action, RmIdentity? who)
    {
        var d = new Dictionary<string, object?> { ["action"] = action };
        if (who != null) { d["server"] = who.Server; d["name"] = who.Name; d["owner"] = who.Owner; }
        return d;
    }

    private static bool Ok(JsonElement? j) => j is { } r && r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;
    private static long Long(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;
    private static string Str(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? new string((v.GetString() ?? "").Where(c => !char.IsControl(c)).Take(40).ToArray()) : "";

    /// <summary>Seed der Tages-Challenge von der Support-Seite. null = (noch) keiner oder keine Verbindung.</summary>
    public static async Task<int?> DayAsync(string supportUrl, string day)
    {
        var b = Body("day", null); b["day"] = day;
        var j = await PostAsync(supportUrl, "day", b);
        return Ok(j) && j!.Value.TryGetProperty("seed", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt32(out var n) && n > 0 ? n : null;
    }

    public static async Task<SolBoard?> BoardAsync(string supportUrl, string server, string day, string? myName, bool timer = false)
    {
        var b = Body("board", null); b["server"] = server; b["day"] = day; if (myName != null) b["name"] = myName; if (timer) b["timer"] = true;
        var j = await PostAsync(supportUrl, "board", b);
        if (!Ok(j)) return null;
        var r = j!.Value;
        var rows = new List<SolRow>();
        if (r.TryGetProperty("rows", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var x in arr.EnumerateArray().Take(20))
            {
                var name = Str(x, "name");
                if (name != "") rows.Add(new SolRow(rows.Count + 1, name, Long(x, "ms"), (int)Long(x, "moves"), myName != null && name.Equals(myName, StringComparison.OrdinalIgnoreCase)));
            }
        SolRow? me = null;
        if (r.TryGetProperty("me", out var m) && m.ValueKind == JsonValueKind.Object && myName != null)
            me = new SolRow((int)Long(m, "rank"), myName, Long(m, "ms"), (int)Long(m, "moves"), true);
        return new SolBoard(rows, (int)Long(r, "total"), me);
    }

    public static async Task<SolSubmit> SubmitAsync(string supportUrl, RmIdentity who, string day, int seed, long ms, int score, string moves)
    {
        var b = Body("submit", who); b["day"] = day; b["seed"] = seed; b["ms"] = ms; b["score"] = score; b["moves"] = moves;
        var j = await PostAsync(supportUrl, "submit", b);
        if (j is not { } r) return new SolSubmit(false, "offline", 0, 0, 0);
        if (!Ok(j)) return new SolSubmit(false, Str(r, "error"), 0, 0, 0);
        return new SolSubmit(true, "", (int)Long(r, "rank"), (int)Long(r, "total"), Long(r, "best"));
    }

    public static async Task PresenceAsync(string supportUrl, RmIdentity who, bool playing)
    {
        var b = Body("presence", who); b["playing"] = playing;
        await PostAsync(supportUrl, "status", b);
    }

    /// <summary>„Abwesend“ an/aus (keine Eingabe seit einigen Minuten). Nur wenn in den Einstellungen erlaubt.</summary>
    public static async Task AwayAsync(string supportUrl, RmIdentity who, bool away)
    {
        var b = Body("away", who); b["away"] = away;
        await PostAsync(supportUrl, "away", b);
    }

    /// <summary>Wer der Genannten gerade Solitär spielt (Name → seit) und wer abwesend ist.</summary>
    public sealed record WhoState(Dictionary<string, DateTimeOffset> Playing, HashSet<string> Away);

    public static async Task<WhoState?> WhoAsync(string supportUrl, string server, IEnumerable<string> names)
    {
        var b = Body("who", null); b["server"] = server; b["names"] = names.Take(200).ToArray();
        var j = await PostAsync(supportUrl, "friends", b);
        if (!Ok(j)) return null;
        var d = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
        if (j!.Value.TryGetProperty("playing", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var x in arr.EnumerateArray()) { var n = Str(x, "name"); if (n != "") d[n] = DateTimeOffset.FromUnixTimeSeconds(Math.Max(0, Long(x, "since"))); }
        var away = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (j.Value.TryGetProperty("away", out var aw) && aw.ValueKind == JsonValueKind.Array)
            foreach (var x in aw.EnumerateArray()) { var n = Str(x, "name"); if (n != "") away.Add(n); }
        return new WhoState(d, away);
    }
}
