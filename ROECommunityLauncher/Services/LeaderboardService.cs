using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>Eine Zeile der Rangliste.</summary>
public sealed class LbRow
{
    public int Rank { get; init; }
    public string Name { get; init; } = "";
    public long Value { get; init; }
    public long Rating { get; init; }
    public long Kill { get; init; }
    public long Survival { get; init; }
    public string Badge { get; init; } = "";   // gold, silver, bronze oder leer
    public bool IsMe { get; set; }
    public bool IsFriend { get; set; }
    public Visibility FriendVisibility => IsFriend ? Visibility.Visible : Visibility.Collapsed;
    public Visibility TrophyVisibility => Rank is >= 1 and <= 3 ? Visibility.Visible : Visibility.Collapsed;
    public Brush TrophyBrush => Rank switch { 1 => Gold, 2 => Silver, _ => Bronze };

    public string RankText => Rank.ToString("N0");
    public string RatingText => Rating.ToString("N0");
    public string KillText => Kill.ToString("N0");
    public string SurvivalText => Survival.ToString("N0");
    public Brush RankBrush => Badge switch
    {
        "gold" => Gold, "silver" => Silver, "bronze" => Bronze, _ => Muted
    };
    public Brush RowBrush => IsMe ? MeRow : Row;
    public Brush RowBorder => IsMe ? MeBorder : Border;
    public FontWeight NameWeight => IsMe ? FontWeights.Black : FontWeights.SemiBold;

    private static readonly Brush Gold = Frozen("#FFC233"), Silver = Frozen("#C9D6E4"), Bronze = Frozen("#D08A52"), Muted = Frozen("#98A1AD"),
        Row = Frozen("#F2101720"), MeRow = Frozen("#F233270F"), Border = Frozen("#1AFFFFFF"), MeBorder = Frozen("#99FF9900");
    private static Brush Frozen(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }
}

/// <summary>Eine Seite der Rangliste.</summary>
public sealed class LbPage
{
    public List<LbRow> Rows { get; init; } = new();
    public int Total { get; init; }
    public DateTimeOffset? Updated { get; init; }
    public DateTimeOffset? SeasonStart { get; init; }
    public DateTimeOffset? SeasonEnd { get; init; }
}

/// <summary>Was der Server anbietet (GET /api/public/v1).</summary>
public sealed class LbInfo
{
    public List<(string Id, string Name)> Regions { get; init; } = new();
    public List<string> Teams { get; init; } = new();
    public List<string> Views { get; init; } = new();
    public List<string> Sorts { get; init; } = new();
    public List<string> Seasons { get; init; } = new();
    public string SeasonLength { get; init; } = "";
}

/// <summary>Ein laufendes Match (Live-Ansicht).</summary>
public sealed class LiveMatch
{
    public bool Private { get; init; }
    public bool Custom { get; init; }
    public bool Training { get; init; }
    public string Title { get; init; } = "";
    public string Tags { get; init; } = "";
    public int Players { get; init; }
    public int Alive { get; init; }
    public int Bots { get; init; }
    public int BotsAlive { get; init; }
    public int Elapsed { get; init; }
    /// <summary>Stärke der Bots, z. B. „leicht/mittel“; leer, wenn unbekannt.</summary>
    public string BotLevel { get; init; } = "";
    /// <summary>Zweite Zeile auf der Matches-Seite: Kennzeichen und Stärke der Bots.</summary>
    public string Details => Private || Bots == 0 || BotLevel == "" ? Tags : (Tags != "" ? Tags + " · " : "") + Loc.T("live_bot_level", BotLevel);

    /// <summary>„easy-medium“ des Servers in Worte. Kommt ein unbekanntes Wort vor, bleibt die Angabe ganz weg.</summary>
    internal static string LevelText(string value)
    {
        var words = value.Split('-').Select(w => w switch
        {
            "easy" => Loc.T("live_bot_easy"), "medium" => Loc.T("live_bot_medium"), "hard" => Loc.T("live_bot_hard"), _ => ""
        }).ToList();
        return words.Contains("") ? "" : string.Join("/", words);
    }

    public string AliveText => Private ? "" : Loc.T("live_alive", Alive, Players);
    public string BotsText => Private || Bots == 0 ? "" : Loc.T("live_bots", BotsAlive, Bots);
    public string ElapsedText => Private || Elapsed <= 0 ? "" : Elapsed >= 60 ? Loc.T("live_elapsed_min", Elapsed / 60, Elapsed % 60) : Loc.T("live_elapsed_s", Elapsed);
    public string Zone { get; init; } = "";
    public double AliveRatio => Players > 0 ? Math.Clamp((double)Alive / Players, 0, 1) : 0;
    public GridLength AliveCol => new(Math.Max(AliveRatio, 0.0001), GridUnitType.Star);
    public GridLength DeadCol => new(Math.Max(1 - AliveRatio, 0.0001), GridUnitType.Star);
    public string ZoneText => Zone;
    public Visibility ZoneVisibility => Zone != "" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility BotsVisibility => BotsText != "" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DetailVisibility => Private ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>Ein Raum, der sich füllt (Matchmaking oder Custom).</summary>
public sealed record LiveRoom
{
    public string Title { get; init; } = "";
    public string Tags { get; init; } = "";
    /// <summary>Warteschlange, Modus und Training: ordnen die Suchen dem Raum zu.</summary>
    public string Queue { get; init; } = "";
    public string Mode { get; init; } = "";
    public bool Training { get; init; }
    public int Searching { get; init; }
    public int Wait { get; init; }
    /// <summary>Tags, dazu wer für diesen Raum noch sucht.</summary>
    // Arabisch: RLM hinter dem Trennpunkt, sonst hängen sich Ziffern an den lateinischen Lauf davor („SOLO TPP · 2 …“)
    public string Info => string.Join(Loc.I.Flow == FlowDirection.RightToLeft ? " · \u200F" : " · ", new[] { Tags, Searching > 0 ? Loc.T("live_q_searching", Searching) : "", Searching > 0 ? LiveQueue.WaitLabel(Wait) : "" }.Where(p => p != ""));
    public int Players { get; init; }
    public int Capacity { get; init; }
    public int StartsIn { get; init; }
    public string Fill => Capacity > 0 ? $"{Players}/{Capacity}" : Players.ToString();
    public string State => StartsIn > 0 ? Loc.T("live_starts", StartsIn) : Loc.T("live_waiting");
    public Brush StateBrush => StartsIn > 0 ? (Brush)Application.Current.FindResource("OrangeBrush") : (Brush)Application.Current.FindResource("MutedBrush");
}

/// <summary>Eine Suche je Warteschlange.</summary>
public sealed class LiveQueue
{
    public string Title { get; init; } = "";
    public string Queue { get; init; } = "";
    public string Mode { get; init; } = "";
    public bool Training { get; init; }
    public int Searching { get; init; }
    public int Wait { get; init; }
    public string SearchingText => Loc.T("live_q_searching", Searching);
    public string WaitText => WaitLabel(Wait);
    public static string WaitLabel(int wait) => wait > 0 ? Loc.T("live_q_wait", wait / 60 > 0 ? $"{wait / 60}:{wait % 60:00}" : $"{wait} s") : "";
}

/// <summary>Eine Region mit ihren Matches und Räumen.</summary>
public sealed class LiveRegion
{
    public string Name { get; init; } = "";
    /// <summary>Kürzel der Region (eu, na, as), zum Zuordnen der Zeilen auf der Spielen-Seite.</summary>
    public string Code { get; init; } = "";
    public bool Up { get; init; }
    public int Online { get; init; }
    public int Searching { get; init; }
    public List<LiveMatch> Matches { get; init; } = new();
    public List<LiveRoom> Rooms { get; init; } = new();
    public List<LiveRoom> Customs { get; init; } = new();
    public List<LiveQueue> Queues { get; init; } = new();
    public Visibility NoMatches => Matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NoRooms => Rooms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NoCustoms => Customs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NoQueues => Queues.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public string Summary => Up ? Loc.T("live_region_sum", Online, Searching, Matches.Count) : Loc.T("stat_offline");
    public double Dim => Up ? 1 : 0.55;

    // Gruppen für Spielen- und Matches-Seite: größte Matches zuerst, dann die längsten
    private List<LiveMatch> Sorted(Func<LiveMatch, bool> which) => Matches.Where(which).OrderByDescending(m => m.Players).ThenByDescending(m => m.Elapsed).ToList();
    public List<LiveMatch> NormalMatches => Sorted(m => !m.Custom && !m.Training);
    public List<LiveMatch> TrainingMatches => Sorted(m => !m.Custom && m.Training);
    public List<LiveMatch> CustomMatches => Sorted(m => m.Custom);
    public int JoinCount => Rooms.Count + Queues.Count;
    public int RunningCount => Matches.Count(m => !m.Custom);
    public int CustomCount => Customs.Count + Matches.Count(m => m.Custom);
    /// <summary>Der erste Reiter mit Inhalt: Mitspielen, Laufend, sonst Custom.</summary>
    public string DefaultTab => JoinCount > 0 ? "join" : RunningCount > 0 ? "running" : "customs";

    /// <summary>Was die aufgeklappte Region zeigt: je Gruppe höchstens max Zeilen, Custom und Training nur als Zahl.</summary>
    public RegionDigest Digest(int max = 3)
    {
        var rooms = Rooms.Take(max).ToList();
        var queues = Queues.Take(max - rooms.Count).ToList();
        var normal = NormalMatches;
        var running = normal.Take(max).ToList();
        return new RegionDigest(rooms, queues, running, Customs.Count, CustomMatches.Count, TrainingMatches.Count,
            JoinCount - rooms.Count - queues.Count + normal.Count - running.Count);
    }

    /// <summary>Die Region, in der mehr suchen als in jeder anderen. null = Gleichstand, niemand sucht oder weniger als zwei Regionen an.</summary>
    public static LiveRegion? TopSearching(IEnumerable<LiveRegion> regions)
    {
        var up = regions.Where(r => r.Up).ToList();
        if (up.Count < 2) return null;
        var best = up.MaxBy(r => r.Searching)!;
        return best.Searching > 0 && up.Count(r => r.Searching == best.Searching) == 1 ? best : null;
    }

    /// <summary>
    /// Suchen, die zu einem offenen Raum gehören (gleiche Warteschlange und Training, gleicher Modus, wenn beide einen haben),
    /// stehen beim ersten solchen Raum statt als eigene Zeile. Die Eingaben bleiben unverändert.
    /// </summary>
    public static (List<LiveRoom> Rooms, List<LiveQueue> Queues) MergeQueues(IEnumerable<LiveRoom> rooms, IEnumerable<LiveQueue> queues)
    {
        var merged = rooms.ToList();
        var rest = new List<LiveQueue>();
        foreach (var q in queues)
        {
            var i = merged.FindIndex(o => q.Queue != "" && o.Queue.Equals(q.Queue, StringComparison.OrdinalIgnoreCase) && o.Training == q.Training
                && (o.Mode == "" || q.Mode == "" || o.Mode.Equals(q.Mode, StringComparison.OrdinalIgnoreCase)));
            if (i < 0) { if (q.Searching > 0) rest.Add(q); }   // niemand sucht: keine Zeile
            else merged[i] = merged[i] with { Searching = merged[i].Searching + q.Searching, Wait = Math.Max(merged[i].Wait, q.Wait) };
        }
        return (merged, rest);
    }
}

/// <summary>Kurzfassung einer Region: gezeigte Zeilen, Zahlen für die Sammelzeilen und was nicht gezeigt wird.</summary>
public sealed record RegionDigest(List<LiveRoom> Rooms, List<LiveQueue> Queues, List<LiveMatch> Running,
    int CustomOpen, int CustomRunning, int Training, int Hidden);

public sealed class LiveState
{
    public bool Running { get; init; }
    public int PlayersOnline { get; init; }
    public DateTimeOffset? Updated { get; init; }
    public List<LiveRegion> Regions { get; init; } = new();
    public int MatchCount => Regions.Sum(r => r.Matches.Count);
    public int Searching => Regions.Sum(r => r.Searching);
    public List<MatchHours> Hours { get; init; } = new();
}

/// <summary>Matchmaking-Zeit: In dieser Zeit spielen alle eine Warteschlange, alles andere ist geschlossen.</summary>
public sealed class MatchHours
{
    public int Id { get; init; }                // Nummer des Eintrags beim Server, 0 = keine
    public string Queue { get; init; } = "";    // z. B. "Squad FPP", leer: eine gemeinsame Warteschlange ohne Teamgröße
    public string Region { get; init; } = "";   // z. B. "EU", leer: alle Regionen
    public string Mode { get; init; } = "";
    public List<string> Maps { get; init; } = new();
    public int Players { get; init; }           // ab so vielen startet ein Match
    public bool PlayersAuto { get; init; }      // Players gilt dann nur im Moment der Abfrage
    public int Searching { get; internal set; }
    public List<(DateTimeOffset From, DateTimeOffset Until)> Times { get; init; } = new();   // sortiert, ohne Überschneidungen
    public List<(string Queue, int Minutes)> Views { get; init; } = new();   // FPP und TPP im Wechsel, leer: kein Wechsel
    public string SmallSize { get; init; } = "";    // z. B. "Duo": so wird bei wenigen Spielern gespielt
    public int SmallBelow { get; init; }            // ... bei weniger als so vielen, 0 = aus
    public (DateTimeOffset At, string Queue)? ViewChange { get; init; }   // der nächste Wechsel

    /// <summary>Zeiten aus <paramref name="hours"/>, bei gleicher Id mit der Zahl der Suchenden aus <paramref name="direct"/>.</summary>
    public static List<MatchHours> WithSearchingFrom(IEnumerable<MatchHours> hours, IReadOnlyCollection<MatchHours> direct) =>
        hours.Select(h =>
        {
            if (h.Id == 0 || direct.FirstOrDefault(d => d.Id == h.Id) is not { } same) return h;
            var copy = (MatchHours)h.MemberwiseClone();
            copy.Searching = same.Searching;
            return copy;
        }).ToList();

    /// <summary>Kommende Zeiten über alle Einträge, nach Beginn sortiert, ohne die laufenden.</summary>
    public static List<(MatchHours Hours, DateTimeOffset From, DateTimeOffset Until)> Schedule(IEnumerable<MatchHours> hours, DateTimeOffset now, int max = 4) =>
        hours.SelectMany(h => h.Times.Where(t => t.From > now).Select(t => (Hours: h, t.From, t.Until))).OrderBy(x => x.From).Take(max).ToList();

    /// <summary>Was in der laufenden Zeit gespielt wird: ab dem Wechsel im Takt von Views, sonst Queue.</summary>
    public string QueueAt(DateTimeOffset now) => ViewAt(now).Queue;

    /// <summary>Der nächste Wechsel in der laufenden Zeit. null = keiner mehr vor ihrem Ende.</summary>
    public (DateTimeOffset At, string Queue)? NextSwitch(DateTimeOffset now) => ViewAt(now).Next;

    // ViewChange gilt nur in der Zeit, in die er fällt; in einer späteren beginnt der Takt mit Views[0] am Anfang der Zeit
    private (string Queue, (DateTimeOffset At, string Queue)? Next) ViewAt(DateTimeOffset now)
    {
        if (Current(now) is not { } c || ViewChange is not { } v) return (Queue, null);
        (DateTimeOffset At, string Queue)? Within(DateTimeOffset at, string queue) => at < c.Until ? (at, queue) : null;
        var earlier = v.At < c.From;
        if (!earlier && now < v.At) return (Queue, Within(v.At, v.Queue));
        var first = earlier ? 0 : Views.FindIndex(x => x.Queue == v.Queue);
        if (Views.Count == 0 || first < 0) return (earlier ? Queue : v.Queue, null);

        var start = earlier ? c.From : v.At;
        var cycle = TimeSpan.FromMinutes(Views.Sum(x => x.Minutes)).Ticks;
        var end = now.AddTicks(-((now - start).Ticks % cycle));   // Beginn des laufenden Durchgangs
        var i = first;
        end = end.AddMinutes(Views[i].Minutes);
        while (now >= end)
        {
            i = (i + 1) % Views.Count;
            end = end.AddMinutes(Views[i].Minutes);
        }
        var current = Views[i].Queue;
        for (var k = 1; k < Views.Count; k++)
        {
            var next = Views[(i + k) % Views.Count];
            if (next.Queue != current) return (current, Within(end, next.Queue));
            end = end.AddMinutes(next.Minutes);
        }
        return (current, null);
    }

    /// <summary>Was in einer kommenden Zeit gespielt wird, mit Wechsel z. B. "Squad FPP + TPP".</summary>
    public string ComingQueue()
    {
        var queues = Views.Select(v => v.Queue).Distinct().ToList();
        if (queues.Count == 0) return Queue;
        var parts = queues.Select(q => q.Split(' ', 2)).ToList();
        if (parts.All(p => p.Length == 2 && p[0] == parts[0][0]))
            return parts[0][0] + " " + string.Join(" + ", parts.Select(p => p[1]));
        return string.Join(" + ", queues);
    }

    /// <summary>Die Zeit, die gerade läuft (From &lt;= now &lt; Until).</summary>
    public (DateTimeOffset From, DateTimeOffset Until)? Current(DateTimeOffset now)
    {
        foreach (var t in Times) if (t.From <= now && now < t.Until) return t;
        return null;
    }

    /// <summary>Die nächste Zeit, die noch nicht begonnen hat.</summary>
    public (DateTimeOffset From, DateTimeOffset Until)? Next(DateTimeOffset now)
    {
        foreach (var t in Times) if (t.From > now) return t;
        return null;
    }
}

/// <summary>
/// Rangliste über die öffentliche Schnittstelle des Servers (Barrufets PUBLIC-API, Version 1):
/// https://&lt;Serveradresse&gt;/api/public/v1 (seit 15.12.2026 bei ROE-OS; ältere Server: https://admin.&lt;Serveradresse&gt;/api/public/v1,
/// wird automatisch versucht). Nur lesen, ohne Anmeldung, ohne Konto-Token.
/// Der Server baut eine Rangliste höchstens jede Minute neu; der Launcher fragt nur, wenn die Seite offen ist,
/// höchstens jede Minute je Auswahl, und schickt dabei das ETag mit (unverändert: 304 ohne Inhalt).
/// </summary>
public static class LeaderboardService
{
    private const int MaxBytes = 512 * 1024;
    private static readonly HttpClient Http = new(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = MaxBytes };
    private static readonly Dictionary<string, (DateTime At, string? ETag, string Body)> Cache = new();
    private static readonly Regex Word = new("^[a-z0-9-]{1,16}$");

    static LeaderboardService() => Http.DefaultRequestHeaders.UserAgent.ParseAdd($"ROECommunityLauncher/{UpdateService.Current.ToString(3)}");

    /// <summary>Basisadresse für einen Server (nur mit Domain, nicht mit einer IP-Adresse). null = keine.</summary>
    public static string? Base(string? serverAddress)
    {
        var host = (serverAddress ?? "").Trim().ToLowerInvariant();
        var colon = host.LastIndexOf(':');
        if (colon > 0 && !host.Contains(']')) host = host[..colon];
        if (host == "" || IPAddress.TryParse(host, out _)) return null;
        if (!Regex.IsMatch(host, @"^[a-z0-9-]{1,63}(\.[a-z0-9-]{1,63})+$")) return null;
        return $"https://{host}/api/public/v1";
    }

    /// <summary>
    /// Abruf mit Ausweichadresse: Die öffentliche Schnittstelle liegt bei ROE-OS seit 15.12.2026 direkt unter der Domain
    /// (vorher unter admin.&lt;Domain&gt;, das jetzt weiterleitet). Antwortet die Hauptadresse nicht mit JSON, wird
    /// admin.&lt;Domain&gt; versucht; welche geklappt hat, merkt sich der Launcher je Server.
    /// </summary>
    private static readonly Dictionary<string, bool> UseAdmin = new();
    private static async Task<string?> GetAsync(string url, TimeSpan fresh)
    {
        var u = new Uri(url);
        var host = u.Host;
        var alt = new UriBuilder(u) { Host = "admin." + host }.Uri.AbsoluteUri;
        if (UseAdmin.TryGetValue(host, out var admin) && admin) return await GetOneAsync(alt, fresh);
        var body = await GetOneAsync(url, fresh);
        if (!string.IsNullOrEmpty(body)) { UseAdmin[host] = false; return body; }
        if (UseAdmin.ContainsKey(host)) return body;
        var other = await GetOneAsync(alt, fresh);
        if (!string.IsNullOrEmpty(other)) { UseAdmin[host] = true; return other; }
        return body ?? other;
    }

    private static async Task<string?> GetOneAsync(string url, TimeSpan fresh)
    {
        if (Cache.TryGetValue(url, out var c) && DateTime.UtcNow - c.At < fresh) return c.Body;
        var uri = new Uri(url);
        ActivityLog.Net($"HTTPS {uri.Host} · public API {uri.AbsolutePath.Split('/').Last()}");
        using var req = new HttpRequestMessage(HttpMethod.Get, uri);
        if (c.ETag is { } tag) req.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(tag));
        try
        {
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            if (resp.StatusCode == HttpStatusCode.NotModified && c.Body != null) { Cache[url] = (DateTime.UtcNow, c.ETag, c.Body); return c.Body; }
            if (resp.StatusCode == HttpStatusCode.NotFound) return "";            // nicht auf der Liste / Schnittstelle aus
            if (!resp.IsSuccessStatusCode) return null;
            if (resp.Content.Headers.ContentLength > MaxBytes) return null;
            var body = await resp.Content.ReadAsStringAsync();
            if (body.Length > MaxBytes) return null;
            if (!body.TrimStart().StartsWith('{')) return null;   // z. B. eine Webseite statt JSON nach einer Weiterleitung
            Cache[url] = (DateTime.UtcNow, resp.Headers.ETag?.ToString(), body);
            return body;
        }
        catch (Exception ex) { Log.Write("leaderboard: " + ex.Message); return null; }
    }

    private static string Str(JsonElement e, string k, int max = 64) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? Clean(v.GetString(), max) : "";
    private static string Clean(string? s, int max) => new string((s ?? "").Where(ch => !char.IsControl(ch)).Take(max).ToArray()).Trim();
    // Zahlen kommen teils als Kommazahl (z. B. "elapsed_seconds": 707.0)
    private static long Num(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number
            ? (v.TryGetInt64(out var n) ? n : v.TryGetDouble(out var d) && double.IsFinite(d) ? (long)Math.Clamp(Math.Round(d), long.MinValue / 2, long.MaxValue / 2) : 0) : 0;
    private static DateTimeOffset? Time(JsonElement e, string k) =>
        Num(e, k) is > 0 and var t ? DateTimeOffset.FromUnixTimeSeconds(t) : null;
    private static List<string> Words(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? "").Where(w => Word.IsMatch(w)).Take(10).ToList() : new();

    /// <summary>Was der Server anbietet. null = keine Verbindung, leere Regionen = keine öffentliche Schnittstelle.</summary>
    public static async Task<LbInfo?> InfoAsync(string baseUrl)
    {
        var body = await GetAsync(baseUrl, TimeSpan.FromMinutes(10));
        if (body == null) return null;
        if (body == "") return new LbInfo();
        try
        {
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            var regions = new List<(string, string)>();
            if (r.TryGetProperty("regions", out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var x in arr.EnumerateArray().Take(12))
                {
                    var id = Str(x, "region", 16);
                    if (id == "" && x.TryGetProperty("zone", out var z) && z.ValueKind == JsonValueKind.Number) id = z.GetRawText();
                    if (Word.IsMatch(id)) regions.Add((id, Str(x, "name", 40) is { Length: > 0 } n ? n : id.ToUpperInvariant()));
                }
            var lb = r.TryGetProperty("leaderboard", out var l) ? l : default;
            bool has = lb.ValueKind == JsonValueKind.Object;
            return new LbInfo
            {
                Regions = regions,
                Teams = has ? Words(lb, "teams") : new() { "solo", "squad" },
                Views = has ? Words(lb, "views") : new() { "tpp", "fpp" },
                Sorts = has ? Words(lb, "sorts") : new() { "rating" },
                Seasons = has ? Words(lb, "seasons") : new() { "current" },
                SeasonLength = has && lb.TryGetProperty("season_length", out var sl) ? (sl.ValueKind == JsonValueKind.Number ? sl.GetRawText() : sl.GetString() ?? "") : ""
            };
        }
        catch { return null; }
    }

    private static string Query(string region, string team, string view, string sort, string season) =>
        $"region={Uri.EscapeDataString(region)}&team={Uri.EscapeDataString(team)}&view={Uri.EscapeDataString(view)}&sort={Uri.EscapeDataString(sort)}&season={Uri.EscapeDataString(season)}";

    private static LbRow Row(JsonElement x) => new()
    {
        Rank = (int)Math.Clamp(Num(x, "rank"), 0, 1_000_000), Name = Str(x, "name", 32),
        Value = Num(x, "value"), Rating = Num(x, "rating"), Kill = Num(x, "kill"), Survival = Num(x, "survival"),
        Badge = Str(x, "badge", 8) is var b && b is "gold" or "silver" or "bronze" ? b : ""
    };

    /// <summary>Eine Seite. null = keine Verbindung.</summary>
    public static async Task<LbPage?> PageAsync(string baseUrl, string region, string team, string view, string sort, string season, int offset, int limit = 100)
    {
        var body = await GetAsync($"{baseUrl}/leaderboard?{Query(region, team, view, sort, season)}&limit={limit}&offset={offset}", TimeSpan.FromSeconds(60));
        if (body == null) return null;
        if (body == "") return new LbPage();
        try
        {
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            var rows = new List<LbRow>();
            if (r.TryGetProperty("rows", out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var x in arr.EnumerateArray().Take(500)) { var row = Row(x); if (row.Name != "") rows.Add(row); }
            var s = r.TryGetProperty("season", out var se) && se.ValueKind == JsonValueKind.Object ? se : default;
            return new LbPage
            {
                Rows = rows, Total = (int)Math.Clamp(Num(r, "total"), 0, 10_000_000), Updated = Time(r, "updated"),
                SeasonStart = s.ValueKind == JsonValueKind.Object ? Time(s, "start") : null,
                SeasonEnd = s.ValueKind == JsonValueKind.Object ? Time(s, "end") : null
            };
        }
        catch { return null; }
    }

    /// <summary>Die Zeile eines Spielers. null = nicht auf der Liste oder keine Verbindung.</summary>
    public static async Task<LbRow?> PlayerAsync(string baseUrl, string region, string team, string view, string sort, string season, string name)
    {
        name = name.Trim();
        if (name == "" || name.Length > 32) return null;
        var body = await GetAsync($"{baseUrl}/leaderboard/player?{Query(region, team, view, sort, season)}&name={Uri.EscapeDataString(name)}", TimeSpan.FromSeconds(60));
        if (string.IsNullOrEmpty(body)) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("player", out var p) && p.ValueKind == JsonValueKind.Object && Row(p) is { Name.Length: > 0 } row ? row : null;
        }
        catch { return null; }
    }
    private static string Up(string s) => s.ToUpperInvariant();
    private static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => p != ""));
    private static string ModeMap(JsonElement x) => Join(Str(x, "mode_title", 30) is { Length: > 0 } m ? m : Str(x, "mode", 20), Str(x, "map_title", 30));

    private static bool IsTraining(JsonElement x) =>
        x.TryGetProperty("training", out var t) && t.ValueKind == JsonValueKind.True || Str(x, "mode", 20) == "training";

    /// <summary>Laufzeit eines Matches: elapsed_seconds, sonst aus einer Startzeit (unix) und dem Stand der Antwort.</summary>
    private static int ElapsedOf(JsonElement m, long updated)
    {
        foreach (var k in new[] { "elapsed_seconds", "elapsed", "duration_seconds", "seconds" })
            if (Num(m, k) is > 0 and var v) return (int)Math.Clamp(v, 0, 86400);
        foreach (var k in new[] { "started", "start", "started_at", "start_time" })
            if (Num(m, k) is > 1_000_000_000 and var t)
                return (int)Math.Clamp((updated > 0 ? updated : DateTimeOffset.UtcNow.ToUnixTimeSeconds()) - t, 0, 86400);
        return 0;
    }

    /// <summary>Zone: „Phase 30 von 50 · nächste Schließung in 2 min 32 s“ (zone_stage: stage, last_stage, next_closing_seconds).</summary>
    private static string ZoneOf(JsonElement m)
    {
        if (!m.TryGetProperty("zone_stage", out var z) || z.ValueKind != JsonValueKind.Object) return "";
        var stage = Num(z, "stage"); var last = Num(z, "last_stage"); var next = Num(z, "next_closing_seconds");
        if (stage <= 0) return "";
        var phase = last > 0 ? Loc.T("live_zone_of", stage, last) : Loc.T("live_zone", stage);
        if (next <= 0) return phase;
        var t = next >= 60 ? Loc.T("live_elapsed_min", next / 60, next % 60) : Loc.T("live_elapsed_s", next);
        return phase + " · " + Loc.T("live_zone_next", t);
    }

    /// <summary>"squad-fpp" wird zu "Squad FPP".</summary>
    private static string QueueText(string raw) =>
        string.Join(" ", raw.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(p => p is "fpp" or "tpp" ? Up(p) : Up(p[..1]) + p[1..]));

    /// <summary>Matchmaking-Zeiten aus /matches ("hours"). Ältere Server: Feld fehlt, leere Liste. Kaputte Einträge werden übersprungen.</summary>
    internal static List<MatchHours> ParseHours(JsonElement root)
    {
        var list = new List<MatchHours>();
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("hours", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var h in arr.EnumerateArray())
        {
            if (list.Count >= 10) break;
            if (h.ValueKind != JsonValueKind.Object) continue;
            try
            {
                var raw = new List<(DateTimeOffset From, DateTimeOffset Until)>();
                void Add(JsonElement t)
                {
                    if (t.ValueKind != JsonValueKind.Object) return;
                    long from = Num(t, "from"), until = Num(t, "until");
                    if (from > 0 && until > from && until < 100_000_000_000)
                        raw.Add((DateTimeOffset.FromUnixTimeSeconds(from), DateTimeOffset.FromUnixTimeSeconds(until)));
                }
                if (h.TryGetProperty("running", out var run)) Add(run);
                if (h.TryGetProperty("coming", out var coming) && coming.ValueKind == JsonValueKind.Array)
                    foreach (var t in coming.EnumerateArray().Take(40)) Add(t);
                var times = new List<(DateTimeOffset From, DateTimeOffset Until)>();
                foreach (var t in raw.OrderBy(v => v.From))
                {
                    if (times.Count > 0 && t.From <= times[^1].Until)
                    {
                        if (t.Until > times[^1].Until) times[^1] = (times[^1].From, t.Until);
                    }
                    else times.Add(t);
                }
                if (times.Count == 0) continue;

                var maps = new List<string>();
                if (h.TryGetProperty("rotation", out var rot) && rot.ValueKind == JsonValueKind.Array)
                    foreach (var x in rot.EnumerateArray().Take(30))
                    {
                        if (x.ValueKind != JsonValueKind.Object) continue;
                        var map = Str(x, "map_title", 30) is { Length: > 0 } mt ? mt : Str(x, "map", 30);
                        if (map == "") continue;
                        var mode = Str(x, "mode", 20);
                        if (mode != "" && mode != "normal") map += $" ({(Str(x, "mode_title", 30) is { Length: > 0 } title ? title : mode)})";
                        if (!maps.Contains(map)) maps.Add(map);
                    }
                if (maps.Count == 0 && h.TryGetProperty("maps", out var plain) && plain.ValueKind == JsonValueKind.Array)
                    maps = plain.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
                        .Select(x => Clean(x.GetString(), 30)).Where(s => s != "").Distinct().Take(30).ToList();

                var sized = !(h.TryGetProperty("sized", out var sz) && sz.ValueKind == JsonValueKind.False);
                var queue = sized ? QueueText(Str(h, "queue", 24)) : "";

                var views = new List<(string Queue, int Minutes)>();
                if (sized && h.TryGetProperty("views", out var vs) && vs.ValueKind == JsonValueKind.Array)
                    foreach (var x in vs.EnumerateArray().Take(30))
                    {
                        if (x.ValueKind != JsonValueKind.Object) continue;
                        var q = QueueText(Str(x, "queue", 24));
                        var minutes = Num(x, "minutes");
                        if (q != "" && minutes is >= 1 and <= 1440 && views.Count < 6) views.Add((q, (int)minutes));
                    }
                if (views.Count < 2) views.Clear();

                var smallSize = ""; var smallBelow = 0;
                if (h.TryGetProperty("small", out var small) && small.ValueKind == JsonValueKind.Object)
                {
                    var size = Str(small, "size", 12);
                    var below = (int)Math.Clamp(Num(small, "below"), 0, 1000);
                    if (size != "" && below > 0) { smallSize = Up(size[..1]) + size[1..]; smallBelow = below; }
                }

                (DateTimeOffset At, string Queue)? change = null;
                if (sized && h.TryGetProperty("view_change", out var vc) && vc.ValueKind == JsonValueKind.Object)
                {
                    var at = Num(vc, "at");
                    var q = QueueText(Str(vc, "queue", 24));
                    if (at > 0 && at < 100_000_000_000 && q != "") change = (DateTimeOffset.FromUnixTimeSeconds(at), q);
                }

                var region = Str(h, "region", 16);
                list.Add(new MatchHours
                {
                    Id = (int)Math.Clamp(Num(h, "id"), 0, int.MaxValue),
                    Queue = queue, Region = region.Equals("all", StringComparison.OrdinalIgnoreCase) ? "" : Up(region),
                    Mode = Str(h, "mode_title", 30) is { Length: > 0 } m ? m : Str(h, "mode", 20), Maps = maps,
                    Players = (int)Math.Clamp(Num(h, "players"), 0, 1000),
                    PlayersAuto = h.TryGetProperty("players_auto", out var pa) && pa.ValueKind == JsonValueKind.True,
                    Searching = (int)Math.Clamp(Num(h, "searching"), 0, 100_000), Times = times.Take(20).ToList(),
                    Views = views, SmallSize = smallSize, SmallBelow = smallBelow, ViewChange = change
                });
            }
            catch (Exception ex) { Log.Write("matchmaking hours: " + ex.Message); }
        }
        return list;
    }

    /// <summary>Laufende Matches und Räume aller Regionen. null = keine Verbindung oder keine öffentliche Schnittstelle.</summary>
    public static async Task<LiveState?> MatchesAsync(string baseUrl)
    {
        var body = await GetAsync($"{baseUrl}/matches", TimeSpan.FromSeconds(4));
        if (string.IsNullOrEmpty(body)) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            var updated = Num(r, "updated");
            var regions = new List<LiveRegion>();
            if (r.TryGetProperty("regions", out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var g in arr.EnumerateArray().Take(12))
                {
                    var matches = new List<LiveMatch>();
                    if (g.TryGetProperty("matches", out var ms) && ms.ValueKind == JsonValueKind.Array)
                        foreach (var m in ms.EnumerateArray().Take(100))
                        {
                            bool priv = m.TryGetProperty("private", out var p) && p.ValueKind == JsonValueKind.True;
                            bool custom = m.TryGetProperty("custom", out var c) && c.ValueKind == JsonValueKind.True;
                            matches.Add(priv
                                ? new LiveMatch { Private = true, Custom = true, Title = Loc.T("live_private"), Tags = Loc.T("live_custom") }
                                : new LiveMatch
                                {
                                    Custom = custom, Training = Str(m, "mode", 20) == "training", Title = custom && Str(m, "name", 40) is { Length: > 0 } n ? n : ModeMap(m),
                                    Tags = Join(custom ? Loc.T("live_custom") : "", custom ? ModeMap(m) : "", Up(Str(m, "team", 8)), Up(Str(m, "view", 4))),
                                    Players = (int)Num(m, "players"), Alive = (int)Num(m, "alive"), Bots = (int)Num(m, "bots"),
                                    BotsAlive = (int)Num(m, "bots_alive"), Elapsed = ElapsedOf(m, updated), Zone = ZoneOf(m),
                                    BotLevel = LiveMatch.LevelText(Str(m, "bot_difficulty", 40))
                                });
                        }
                    var rooms = new List<LiveRoom>();
                    if (g.TryGetProperty("open_rooms", out var os) && os.ValueKind == JsonValueKind.Array)
                        foreach (var o in os.EnumerateArray().Take(50))
                            rooms.Add(new LiveRoom
                            {
                                Title = ModeMap(o), Tags = Up(Str(o, "queue", 20).Replace('-', ' ')),
                                Queue = Str(o, "queue", 24), Mode = Str(o, "mode", 20), Training = IsTraining(o),
                                Players = (int)Num(o, "players"), Capacity = (int)Num(o, "capacity"),
                                StartsIn = Str(o, "state", 10) == "starting" ? (int)Math.Clamp(Num(o, "starts_in_seconds"), 0, 3600) : 0
                            });
                    var customs = new List<LiveRoom>();
                    if (g.TryGetProperty("custom_rooms", out var cs) && cs.ValueKind == JsonValueKind.Array)
                        foreach (var o in cs.EnumerateArray().Take(50))
                        {
                            if (o.TryGetProperty("private", out var p) && p.ValueKind == JsonValueKind.True)
                            { customs.Add(new LiveRoom { Title = Loc.T("live_private"), Tags = Loc.T("live_custom") }); continue; }
                            customs.Add(new LiveRoom
                            {
                                Title = Str(o, "name", 40) is { Length: > 0 } n ? n : ModeMap(o),
                                Tags = Join(ModeMap(o), Up(Str(o, "team", 8)), Up(Str(o, "view", 4)),
                                    o.TryGetProperty("bots", out var b) && b.ValueKind == JsonValueKind.True ? Loc.T("live_with_bots") : ""),
                                Players = (int)Num(o, "players"), Capacity = (int)Num(o, "capacity")
                            });
                        }
                    var queues = new List<LiveQueue>();
                    if (g.TryGetProperty("queues", out var qs) && qs.ValueKind == JsonValueKind.Array)
                        foreach (var q in qs.EnumerateArray().Take(30))
                        {
                            var name = Up(Str(q, "queue", 24).Replace('-', ' '));
                            var mode = Str(q, "mode", 20);
                            queues.Add(new LiveQueue
                            {
                                Title = Join(name, mode != "" && mode != "normal" ? mode : "", q.TryGetProperty("training", out var tr) && tr.ValueKind == JsonValueKind.True ? "Training" : ""),
                                Queue = Str(q, "queue", 24), Mode = mode, Training = IsTraining(q),
                                Searching = (int)Num(q, "searching"), Wait = (int)Math.Clamp(Num(q, "longest_wait_seconds"), 0, 86400)
                            });
                        }
                    (rooms, queues) = LiveRegion.MergeQueues(rooms, queues);
                    regions.Add(new LiveRegion
                    {
                        Name = Str(g, "name", 40) is { Length: > 0 } rn ? rn : Up(Str(g, "region", 16)),
                        Code = Str(g, "region", 16).ToLowerInvariant(),
                        Up = !(g.TryGetProperty("up", out var u) && u.ValueKind == JsonValueKind.False),
                        Online = (int)Num(g, "online"), Searching = (int)Num(g, "searching"), Matches = matches, Rooms = rooms, Customs = customs, Queues = queues
                    });
                }
            return new LiveState
            {
                Running = !(r.TryGetProperty("running", out var run) && run.ValueKind == JsonValueKind.False),
                PlayersOnline = (int)Num(r, "players_online"), Updated = Time(r, "updated"), Regions = regions, Hours = ParseHours(r)
            };
        }
        catch { return null; }
    }
}
