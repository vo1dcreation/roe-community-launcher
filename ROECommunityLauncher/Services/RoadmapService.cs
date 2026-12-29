using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>Ein Eintrag der Roadmap (Bug oder Idee).</summary>
public sealed class RmItem
{
    public int Id { get; init; }
    public string Type { get; init; } = "idea";      // bug, idea
    public string Status { get; init; } = "open";    // open, planned, progress, done
    public string Title { get; init; } = "";
    public string Body { get; init; } = "";
    public string Author { get; init; } = "";
    public int Score { get; set; }
    public int Comments { get; init; }
    public DateTimeOffset Created { get; init; }
    public int MyVote { get; set; }
    public string Version { get; init; } = "";

    public string ScoreText => Score.ToString("N0");
    public string TypeText => Loc.T(Type == "bug" ? "rm_type_bug" : "rm_type_idea");
    public Brush TypeBrush => Type == "bug" ? Bug : Idea;
    public string StatusText => Loc.T("rm_status_" + Status);
    public Brush StatusBrush => Status switch { "planned" => Planned, "progress" => Progress, "done" => Done, _ => Open };
    public string Meta => Version != ""
        ? $"{Loc.T("rm_version_meta", Version)} · {Dates.Day(Created)}"
        : $"{Bidi.Name(Author)} · {Bidi.Mark()}{Dates.Day(Created)} · {Loc.T("rm_comment_count", Comments)}";
    public Brush UpBrush => MyVote > 0 ? Up : Neutral;
    public Brush DownBrush => MyVote < 0 ? Down : Neutral;

    private static readonly Brush Bug = F("#E5484D"), Idea = F("#5B9BD5"), Open = F("#8C9BAB"), Planned = F("#5B9BD5"),
        Progress = F("#FF9900"), Done = F("#46A758"), Up = F("#FF9900"), Down = F("#5B9BD5"), Neutral = F("#718396");
    private static Brush F(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }
}

public sealed class RmComment
{
    public string Author { get; init; } = "";
    public bool Staff { get; init; }
    public string Body { get; init; } = "";
    public DateTimeOffset Created { get; init; }
    public string Head => Staff ? $"{Bidi.Name(Author)} · {Loc.T("rm_team")} · {Bidi.Mark()}{Dates.Stamp(Created)}" : $"{Bidi.Name(Author)} · {Bidi.Mark()}{Dates.Stamp(Created)}";
    public Brush HeadBrush => Staff ? (Brush)Application.Current.FindResource("OrangeBrush") : Brushes.White;
}

/// <summary>Wer schreibt oder abstimmt: Server, Spielername und Fingerabdruck (wie bei den Avataren).</summary>
public sealed record RmIdentity(string Server, string Name, string Owner);

/// <summary>
/// Roadmap über die Support-Seite (api/roadmap.php). Lesen geht ohne Konto; Vorschlagen, Abstimmen und Kommentieren
/// mit dem gewählten Spielerkonto. Gesendet werden Servername, Spielername und der Fingerabdruck der Avatare;
/// der Kontoschlüssel selbst verlässt den PC nie.
/// </summary>
public static class RoadmapService
{
    private static readonly HttpClient Http = new(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(10) };

    static RoadmapService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("ROECommunityLauncher/" + UpdateService.Current.ToString(3));
        Http.DefaultRequestHeaders.Add("X-RoE-Launcher", UpdateService.Current.ToString(3));
    }

    public static bool Enabled(string? supportUrl) => ReportService.Community(supportUrl);

    public static RmIdentity? Identity(string? server, RoeAccount? account) =>
        server is { Length: > 0 } && account is { Name.Length: > 0, Token.Length: > 0 }
            ? new RmIdentity(AvatarService.ServerKey(server), account.Name, AvatarService.Fingerprint(server, account.Token)) : null;

    private static Dictionary<string, object?> Body(string action, RmIdentity? who, object? extra = null)
    {
        var d = new Dictionary<string, object?> { ["action"] = action };
        if (who != null) { d["server"] = who.Server; d["name"] = who.Name; d["owner"] = who.Owner; }
        if (extra != null)
            foreach (var p in extra.GetType().GetProperties()) d[p.Name] = p.GetValue(extra);
        return d;
    }

    private static async Task<JsonElement?> PostAsync(string supportUrl, Dictionary<string, object?> body)
    {
        var url = supportUrl.TrimEnd('/') + "/api/roadmap.php";
        ActivityLog.Net($"HTTPS {new Uri(url).Host} · roadmap");
        try
        {
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var resp = await SupportGate.TrackAsync(() => Http.PostAsync(url, content));
            var text = await resp.Content.ReadAsStringAsync();
            if (text.Length > 1024 * 1024) return null;
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }
        catch (Exception ex) { Log.Write("roadmap: " + ex.Message); return null; }
    }

    private static string Str(JsonElement e, string k, int max) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String
            ? new string((v.GetString() ?? "").Where(c => c == '\n' || !char.IsControl(c)).Take(max).ToArray()).Trim() : "";
    private static int Int(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;
    private static DateTimeOffset Time(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) && n > 0 ? DateTimeOffset.FromUnixTimeSeconds(n) : DateTimeOffset.UnixEpoch;

    private static RmItem Item(JsonElement x) => new()
    {
        Id = Int(x, "id"), Type = Str(x, "type", 8) == "bug" ? "bug" : "idea",
        Status = Str(x, "status", 12) is var s && s is "planned" or "progress" or "done" ? s : "open",
        Title = Str(x, "title", 120), Body = Str(x, "body", 2100), Author = Str(x, "author", 40),
        Version = Str(x, "version", 16), Score = Int(x, "score"), Comments = Int(x, "comments"), Created = Time(x, "created"), MyVote = Math.Clamp(Int(x, "my_vote"), -1, 1)
    };

    /// <summary>Einträge einer Ansicht (ideas, roadmap, done). null = keine Verbindung.</summary>
    public static async Task<(List<RmItem> Items, Dictionary<string, int> Counts)?> ListAsync(string supportUrl, string view, string type, string order, RmIdentity? who)
    {
        var j = await PostAsync(supportUrl, Body("list", who, new { view, type, order }));
        if (j is not { } r || !r.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True) return null;
        var items = new List<RmItem>();
        if (r.TryGetProperty("items", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var x in arr.EnumerateArray().Take(200)) { var it = Item(x); if (it.Id > 0 && it.Title != "") items.Add(it); }
        var counts = new Dictionary<string, int>();
        if (r.TryGetProperty("counts", out var c) && c.ValueKind == JsonValueKind.Object)
            foreach (var k in new[] { "ideas", "roadmap", "done" }) counts[k] = Int(c, k);
        return (items, counts);
    }

    /// <summary>Ein Eintrag mit Kommentaren. null = nicht gefunden oder keine Verbindung.</summary>
    public static async Task<(RmItem Item, List<RmComment> Comments)?> GetAsync(string supportUrl, int id, RmIdentity? who)
    {
        var j = await PostAsync(supportUrl, Body("get", who, new { id }));
        if (j is not { } r || !r.TryGetProperty("item", out var it)) return null;
        var list = new List<RmComment>();
        if (r.TryGetProperty("comment_list", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var x in arr.EnumerateArray().Take(300))
                list.Add(new RmComment { Author = Str(x, "author", 60), Staff = x.TryGetProperty("staff", out var s) && s.ValueKind == JsonValueKind.True, Body = Str(x, "body", 1100), Created = Time(x, "created") });
        return (Item(it), list);
    }

    /// <summary>Schreibende Aktionen. Rückgabe: "" = ok, sonst ein lesbarer Fehler.</summary>
    public static async Task<string> CreateAsync(string supportUrl, RmIdentity who, string type, string title, string body) =>
        Result(await PostAsync(supportUrl, Body("create", who, new { type, title, body })));

    public static async Task<string> VoteAsync(string supportUrl, RmIdentity who, int id, int value) =>
        Result(await PostAsync(supportUrl, Body("vote", who, new { id, value })));

    public static async Task<string> CommentAsync(string supportUrl, RmIdentity who, int id, string body) =>
        Result(await PostAsync(supportUrl, Body("comment", who, new { id, body })));

    private static string Result(JsonElement? j)
    {
        if (j is not { } r) return Loc.T("rm_err_offline");
        if (r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True) return "";
        return (r.TryGetProperty("error", out var e) ? e.GetString() : "") switch
        {
            "identity" => Loc.T("rm_err_identity"),
            "limit" => Loc.T("rm_err_limit"),
            "title" => Loc.T("rm_err_title"),
            "body" => Loc.T("rm_err_body"),
            "not_found" => Loc.T("rm_err_gone"),
            _ => Loc.T("rm_err")
        };
    }
}
