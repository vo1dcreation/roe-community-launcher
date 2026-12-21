using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>Öffentliches Profil eines Spielers (Support-Seite, api/profile.php).</summary>
public sealed class PlayerProfile
{
    public string Name = "";
    public bool Launcher;
    public string Country = "";
    public string Banner = "";        // leer = Standard (Wallpaper)
    public List<string> Langs = new();
    public string Bio = "";
    public Dictionary<string, string> Links = new();
    public string Mail = "all";       // all, friends, none
    public DateTime? Since;
    public long SolBestMs;
    public int SolDays;
    /// <summary>Abzeichen (Belohnungen vom Team), sortiert wie im Katalog.</summary>
    public List<PlayerBadge> Badges = new();
}

/// <summary>Eine Nachricht. Out = von mir gesendet (dann ist To der Empfänger), sonst empfangen (From = Absender).</summary>
public sealed record MailItem(int Id, string From, string Body, DateTimeOffset At, bool Read, bool Reported, bool Out = false, string To = "")
{
    /// <summary>Gesprächspartner.</summary>
    public string Peer => Out ? To : From;
}

/// <summary>
/// Profile und Postfach über die Support-Seite (api/profile.php). Lesen eines Profils geht ohne Konto; eigenes Profil,
/// Postfach und Nachrichten nur mit Servername, Spielername und dem Fingerabdruck wie bei Avataren und Roadmap.
/// Der Kontoschlüssel bleibt auf dem PC.
/// </summary>
public static class ProfileService
{
    private static readonly HttpClient Http = new(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>Erlaubte Social-Links: nur Benutzernamen, die Adresse baut der Launcher selbst (wie auf der Support-Seite geprüft).</summary>
    public static readonly (string Key, string Icon, string Color, string Pattern)[] LinkKinds =
    {
        ("twitch", "\uf1e8", "#9146FF", "^[A-Za-z0-9_]{3,25}$"),
        ("youtube", "\uf167", "#FF0000", "^@?[A-Za-z0-9._\\-]{3,30}$"),
        ("tiktok", "\ue07b", "#FFFFFF", "^@?[A-Za-z0-9._]{2,24}$"),
        ("x", "\ue61b", "#FFFFFF", "^@?[A-Za-z0-9_]{1,15}$"),
        ("instagram", "\uf16d", "#E1306C", "^@?[A-Za-z0-9._]{1,30}$"),
        ("steam", "\uf1b6", "#C7D5E0", "^[A-Za-z0-9_\\-]{2,32}$"),
        ("discord", "\uf392", "#5865F2", "^[a-z0-9_.]{2,32}$"),
    };

    /// <summary>Wählbare Sprachen (wie auf der Support-Seite) mit der Flagge, die dafür gezeigt wird.</summary>
    public static readonly (string Lang, string Flag)[] Languages =
    {
        ("de", "de"), ("en", "gb"), ("fr", "fr"), ("es", "es"), ("it", "it"), ("pt", "pt"), ("nl", "nl"), ("pl", "pl"),
        ("cs", "cz"), ("sk", "sk"), ("hu", "hu"), ("ro", "ro"), ("bg", "bg"), ("el", "gr"), ("tr", "tr"), ("ru", "ru"),
        ("uk", "ua"), ("sv", "se"), ("no", "no"), ("da", "dk"), ("fi", "fi"), ("et", "ee"), ("lv", "lv"), ("lt", "lt"),
        ("hr", "hr"), ("sr", "rs"), ("sl", "si"), ("ar", "sa"), ("he", "il"), ("fa", "ir"), ("hi", "in"), ("zh", "cn"),
        ("ja", "jp"), ("ko", "kr"), ("th", "th"), ("vi", "vn"), ("id", "id"), ("ms", "my"), ("tl", "ph"),
    };

    /// <summary>Titelbilder (Assets/Banners, von vo1dhaX). Gleiche Liste wie auf der Support-Seite.</summary>
    public static readonly string[] Banners =
    {
        "roe_polarnacht", "roe_gondel", "roe_helikopter", "roe_leuchtturm", "roe_polarlicht", "roe_lagerfeuer",
        "neon_visier", "schiel_schleim", "hornkobold", "minzgeist", "chaos_alien", "glitch_schaedel", "raumfahrer", "feuergeist",
        "pilzhueter", "einaugen_narr", "eisritter", "sonnenroboter", "pixelphantom", "robo_oktopus", "mutantenfrosch", "blitz_ninja",
        "marshmallow_geist", "kristallwolf", "goblin_mechaniker", "wolkenengel", "aufzieh_ente", "glitch_tv", "schattenkoenigin", "axolotl_pilot"
    };

    private static readonly Dictionary<string, ImageSource> BannerCache = new();

    /// <summary>Titelbild; leer oder unbekannt = Wallpaper. thumb = kleine Vorschau für die Auswahl.</summary>
    public static ImageSource BannerImage(string id, bool thumb = false)
    {
        // Exklusive Titelbilder (Belohnungen) kommen von der Support-Seite; bis sie geladen sind: Wallpaper
        if (RewardService.IsReward(id) && RewardService.Image(id, thumb) is { } rw) return rw;
        var path = Banners.Contains(id) ? $"Assets/Banners/{id}.jpg" : "Assets/wallpaper.jpg";
        var key = path + (thumb ? "|t" : "");
        if (BannerCache.TryGetValue(key, out var img)) return img;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri("pack://application:,,,/" + path);
        bmp.DecodePixelWidth = thumb ? 520 : 1600;
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        return BannerCache[key] = bmp;
    }

    static ProfileService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("ROECommunityLauncher/" + UpdateService.Current.ToString(3));
        Http.DefaultRequestHeaders.Add("X-RoE-Launcher", UpdateService.Current.ToString(3));
    }

    // ---------- Anzeige ----------

    private static readonly Dictionary<string, ImageSource?> FlagCache = new();
    private static string[]? _countries;

    /// <summary>Alle Ländercodes, für die eine Flagge mitgeliefert wird (klein, zwei Buchstaben).</summary>
    public static string[] Countries => _countries ??= LoadCountries();

    private static string[] LoadCountries()
    {
        var list = new List<string>();
        foreach (var c in "ad ae af ag ai al am ao aq ar as at au aw ax az ba bb bd be bf bg bh bi bj bl bm bn bo bq br bs bt bv bw by bz ca cc cd cf cg ch ci ck cl cm cn co cr cu cv cw cx cy cz de dj dk dm do dz ec ee eg eh er es et fi fj fk fm fo fr ga gb gd ge gf gg gh gi gl gm gn gp gq gr gs gt gu gw gy hk hm hn hr ht hu id ie il im in io iq ir is it je jm jo jp ke kg kh ki km kn kp kr kw ky kz la lb lc li lk lr ls lt lu lv ly ma mc md me mf mg mh mk ml mm mn mo mp mq mr ms mt mu mv mw mx my mz na nc ne nf ng ni nl no np nr nu nz om pa pe pf pg ph pk pl pm pn pr ps pt pw py qa re ro rs ru rw sa sb sc sd se sg sh si sj sk sl sm sn so sr ss st sv sx sy sz tc td tf tg th tj tk tl tm tn to tr tt tv tw tz ua ug um us uy uz va vc ve vg vi vn vu wf ws xk ye yt za zm zw".Split(' '))
            list.Add(c);
        return list.ToArray();
    }

    public static ImageSource? Flag(string code)
    {
        code = code.ToLowerInvariant();
        if (code.Length != 2 || !code.All(char.IsAsciiLetterLower)) return null;
        if (FlagCache.TryGetValue(code, out var img)) return img;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri($"pack://application:,,,/Assets/Flags/{code}.png");
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            img = bmp;
        }
        catch { img = null; }
        return FlagCache[code] = img;
    }

    private static CultureInfo UiCulture()
    {
        try { return CultureInfo.GetCultureInfo(Loc.Lang switch { "zh" => "zh-CN", "ar" => "ar-SA", var l => l }); }
        catch { return CultureInfo.InvariantCulture; }
    }

    /// <summary>Ländername in der Sprache des Launchers (CLDR-Tabelle, unabhängig von der Windows-Sprache).</summary>
    public static string CountryName(string code)
    {
        if (code == "") return "";
        code = code.ToLowerInvariant();
        if (CountryNames.ByLang.TryGetValue(Loc.Lang, out var t) && t.TryGetValue(code, out var n)) return n;
        if (CountryNames.ByLang["en"].TryGetValue(code, out var en)) return en;
        return code.ToUpperInvariant();
    }

    /// <summary>Sprachname in der Sprache selbst („Deutsch“, „English“, „Polski“).</summary>
    public static string LanguageName(string lang)
    {
        try
        {
            var n = CultureInfo.GetCultureInfo(lang).NativeName;
            return n.Length > 0 ? char.ToUpper(n[0], CultureInfo.GetCultureInfo(lang)) + n[1..] : lang;
        }
        catch { return lang; }
    }

    public static string LanguageFlag(string lang) => Languages.FirstOrDefault(l => l.Lang == lang).Flag ?? "";

    /// <summary>Adresse zu einem gespeicherten Benutzernamen. Discord hat keine öffentliche Profiladresse (null).</summary>
    public static string? LinkUrl(string kind, string handle)
    {
        var h = Uri.EscapeDataString(handle.TrimStart('@'));
        return kind switch
        {
            "twitch" => "https://www.twitch.tv/" + h,
            "youtube" => "https://www.youtube.com/@" + h,
            "tiktok" => "https://www.tiktok.com/@" + h,
            "x" => "https://x.com/" + h,
            "instagram" => "https://www.instagram.com/" + h,
            "steam" => handle.Length == 17 && handle.All(char.IsAsciiDigit) ? "https://steamcommunity.com/profiles/" + h : "https://steamcommunity.com/id/" + h,
            _ => null
        };
    }

    public static bool LinkValid(string kind, string handle) =>
        LinkKinds.FirstOrDefault(k => k.Key == kind) is { Pattern: { } p } && System.Text.RegularExpressions.Regex.IsMatch(handle, p);

    // ---------- Support-Seite ----------

    private static async Task<JsonElement?> PostAsync(string supportUrl, string action, Dictionary<string, object?> body)
    {
        if (!ReportService.Community(supportUrl)) return null;
        if (action is "me" or "unread" or "rename" && SupportGate.Closed) return null;
        var url = supportUrl.TrimEnd('/') + "/api/profile.php";
        ActivityLog.Net($"HTTPS {new Uri(url).Host} · profile {action}");
        body["action"] = action;
        try
        {
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var resp = await SupportGate.TrackAsync(() => Http.PostAsync(url, content));
            var text = await resp.Content.ReadAsStringAsync();
            if (text.Length > 512 * 1024) return null;
            JsonElement? result = null;
            try { using var doc = JsonDocument.Parse(text); result = doc.RootElement.Clone(); }
            finally
            {
                if (!resp.IsSuccessStatusCode || result is { ValueKind: JsonValueKind.Object } r && r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.False)
                    Log.Write($"profile {action}: HTTP {(int)resp.StatusCode} {(result is { ValueKind: JsonValueKind.Object } ? Err(result) : "")}");
            }
            return result;
        }
        catch (Exception ex) { Log.Write("profile: " + ex.Message); return null; }
    }

    private static Dictionary<string, object?> Who(RmIdentity who) => new() { ["server"] = who.Server, ["name"] = who.Name, ["owner"] = who.Owner };
    /// <summary>Umbenennung im Spiel: Daten vom alten auf den neuen Namen umziehen. Leer = erledigt, sonst Fehlercode.</summary>
    public static async Task<string> RenameAsync(string? supportUrl, string server, string oldName, string newName, string owner)
    {
        if (supportUrl == null) return "off";
        var j = await PostAsync(supportUrl, "rename", new() { ["server"] = server, ["name"] = oldName, ["new_name"] = newName, ["owner"] = owner });
        return Ok(j) ? "" : Err(j);
    }

    private static bool Ok(JsonElement? j) => j is { } r && r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;
    private static string Err(JsonElement? j) => j is { } r && r.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : "offline";
    private static string Str(JsonElement e, string k, int max) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? Clean(v.GetString() ?? "", max) : "";
    private static long Num(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;

    /// <summary>Nur sichtbarer Text, Zeilenumbrüche erlaubt; keine Steuer- und Richtungszeichen.</summary>
    private static string Clean(string s, int max) =>
        new string(s.Where(c => c == '\n' || (!char.IsControl(c) && !(c >= '\u200b' && c <= '\u200f') && !(c >= '\u202a' && c <= '\u202e') && !(c >= '\u2066' && c <= '\u2069'))).Take(max).ToArray());

    private static PlayerProfile Parse(JsonElement p, JsonElement? sol)
    {
        var pr = new PlayerProfile
        {
            Name = Str(p, "name", 40),
            Launcher = p.TryGetProperty("launcher", out var l) && l.ValueKind == JsonValueKind.True,
            Country = Str(p, "country", 2) is var c && c.Length == 2 && c.All(char.IsAsciiLetterLower) ? c : "",
            Bio = Str(p, "bio", 400),
            Banner = Str(p, "banner", 60) is var bn && (Banners.Contains(bn) || RewardService.IsReward(bn)) ? bn : "",
            Mail = Str(p, "mail", 10) is "friends" or "none" ? Str(p, "mail", 10) : "all",
            Since = DateTime.TryParseExact(Str(p, "since", 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null,
        };
        if (p.TryGetProperty("langs", out var ls) && ls.ValueKind == JsonValueKind.Array)
            foreach (var x in ls.EnumerateArray().Take(5))
                if (x.ValueKind == JsonValueKind.String && Languages.Any(k => k.Lang == x.GetString())) pr.Langs.Add(x.GetString()!);
        if (p.TryGetProperty("links", out var lk) && lk.ValueKind == JsonValueKind.Object)
            foreach (var k in LinkKinds)
                if (Str(lk, k.Key, 40) is { Length: > 0 } h && LinkValid(k.Key, h)) pr.Links[k.Key] = h;
        if (p.TryGetProperty("badges", out var bs) && bs.ValueKind == JsonValueKind.Array)
            foreach (var b in bs.EnumerateArray().Take(30))
                if (b.ValueKind == JsonValueKind.Object && Str(b, "id", 60) is var bid && RewardService.IsReward(bid))
                    pr.Badges.Add(new PlayerBadge(bid, Str(b, "note", 120),
                        DateTime.TryParseExact(Str(b, "at", 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var bat) ? bat : null));
        if (sol is { ValueKind: JsonValueKind.Object } s) { pr.SolBestMs = Num(s, "best_ms"); pr.SolDays = (int)Num(s, "days"); }
        return pr;
    }

    /// <summary>Öffentliches Profil. null = keine Verbindung.</summary>
    public static async Task<PlayerProfile?> GetAsync(string supportUrl, string server, string player) =>
        (await GetWithErrorAsync(supportUrl, server, player)).Profile;

    /// <summary>Wie GetAsync, zusätzlich mit Fehlercode.</summary>
    public static async Task<(PlayerProfile? Profile, string Error)> GetWithErrorAsync(string supportUrl, string server, string player)
    {
        var j = await PostAsync(supportUrl, "get", new() { ["server"] = server, ["player"] = player });
        if (!Ok(j) || !j!.Value.TryGetProperty("profile", out var p)) return (null, Err(j));
        return (Parse(p, j.Value.TryGetProperty("solitaire", out var s) ? s : null), "");
    }

    private static readonly Dictionary<(string Server, string Name, string Owner), Task<(PlayerProfile? Profile, int Unread, string Error, List<string> Owned)>> MeInFlight = new();

    /// <summary>Eigenes Profil (legt es beim ersten Mal an) und ungelesene Nachrichten. Gleichzeitige Aufrufe teilen sich eine Anfrage.</summary>
    public static Task<(PlayerProfile? Profile, int Unread, string Error, List<string> Owned)> MeAsync(string supportUrl, RmIdentity who)
    {
        var key = (who.Server, who.Name, who.Owner);
        lock (MeInFlight)
        {
            if (MeInFlight.TryGetValue(key, out var running)) return running;
            var task = MeInFlight[key] = RequestMeAsync(supportUrl, who);
            _ = task.ContinueWith(_ => { lock (MeInFlight) MeInFlight.Remove(key); }, TaskScheduler.Default);
            return task;
        }
    }

    private static async Task<(PlayerProfile? Profile, int Unread, string Error, List<string> Owned)> RequestMeAsync(string supportUrl, RmIdentity who)
    {
        var j = await PostAsync(supportUrl, "me", Who(who));
        if (!Ok(j) || !j!.Value.TryGetProperty("profile", out var p)) return (null, 0, Err(j), new());
        var owned = new List<string>();
        if (j.Value.TryGetProperty("owned", out var ow) && ow.ValueKind == JsonValueKind.Array)
            foreach (var o in ow.EnumerateArray().Take(200))
                if (o.ValueKind == JsonValueKind.String && RewardService.IsReward(o.GetString() ?? "")) owned.Add(o.GetString()!);
        return (Parse(p, null), (int)Num(j.Value, "unread"), "", owned);
    }

    public static async Task<string> SaveAsync(string supportUrl, RmIdentity who, PlayerProfile pr)
    {
        var b = Who(who);
        b["country"] = pr.Country; b["langs"] = pr.Langs; b["bio"] = pr.Bio; b["links"] = pr.Links; b["mail"] = pr.Mail; b["banner"] = pr.Banner;
        var j = await PostAsync(supportUrl, "save", b);
        return Ok(j) ? "" : Err(j);
    }

    public static async Task<bool> EraseAsync(string supportUrl, RmIdentity who) => Ok(await PostAsync(supportUrl, "erase", Who(who)));

    /// <summary>Ungelesene Nachrichten. -1 = unbekannt.</summary>
    /// <summary>Ungelesene Nachrichten (-1 = unbekannt) und freigeschaltete Belohnungen (null = unbekannt).</summary>
    public static async Task<(int Unread, List<string>? Owned)> UnreadAsync(string supportUrl, RmIdentity who)
    {
        var j = await PostAsync(supportUrl, "unread", Who(who));
        if (!Ok(j)) return (-1, null);
        return ((int)Num(j!.Value, "unread"), Owned(j.Value));
    }

    private static List<string>? Owned(JsonElement j)
    {
        if (!j.TryGetProperty("owned", out var ow) || ow.ValueKind != JsonValueKind.Array) return null;
        var owned = new List<string>();
        foreach (var o in ow.EnumerateArray().Take(200))
            if (o.ValueKind == JsonValueKind.String && RewardService.IsReward(o.GetString() ?? "")) owned.Add(o.GetString()!);
        return owned;
    }

    public static async Task<List<MailItem>?> InboxAsync(string supportUrl, RmIdentity who)
    {
        var j = await PostAsync(supportUrl, "inbox", Who(who));
        if (!Ok(j) || !j!.Value.TryGetProperty("mail", out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
        static DateTimeOffset At(JsonElement m) => DateTimeOffset.TryParse(Str(m, "at", 30), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : DateTimeOffset.UtcNow;
        var list = new List<MailItem>();
        foreach (var m in arr.EnumerateArray().Take(200))
            list.Add(new MailItem((int)Num(m, "id"), Str(m, "from", 40), Str(m, "body", 600), At(m),
                m.TryGetProperty("read", out var r) && r.ValueKind == JsonValueKind.True,
                m.TryGetProperty("reported", out var rp) && rp.ValueKind == JsonValueKind.True));
        // Gesendete (ab Server-Stand mit Gesprächsverlauf; ältere Server liefern das Feld nicht)
        if (j.Value.TryGetProperty("sent", out var sent) && sent.ValueKind == JsonValueKind.Array)
            foreach (var m in sent.EnumerateArray().Take(200))
                list.Add(new MailItem((int)Num(m, "id"), "", Str(m, "body", 600), At(m),
                    m.TryGetProperty("read", out var r) && r.ValueKind == JsonValueKind.True, false, true, Str(m, "to", 40)));
        return list;
    }

    /// <summary>Ganzes Gespräch mit einem Spieler für mich löschen. Rückgabe: ungelesene Nachrichten, -1 bei Fehler.</summary>
    public static async Task<int> DeleteThreadAsync(string supportUrl, RmIdentity who, string player)
    {
        var b = Who(who); b["player"] = player;
        var j = await PostAsync(supportUrl, "delete_thread", b);
        return Ok(j) ? (int)Num(j!.Value, "unread") : -1;
    }

    /// <summary>read, delete oder report. Rückgabe: neue Zahl ungelesener Nachrichten, -1 bei Fehler.</summary>
    public static async Task<int> MailActionAsync(string supportUrl, RmIdentity who, string action, int id)
    {
        var b = Who(who); b["id"] = id;
        var j = await PostAsync(supportUrl, action, b);
        return Ok(j) ? (int)Num(j!.Value, "unread") : -1;
    }

    /// <summary>Senden. Rückgabe: leer = gesendet, sonst Fehlercode (to, empty, no_launcher, closed, banned, limit, offline).</summary>
    public static async Task<string> SendAsync(string supportUrl, RmIdentity who, string to, string body)
    {
        var b = Who(who); b["to"] = to; b["body"] = body;
        var j = await PostAsync(supportUrl, "send", b);
        return Ok(j) ? "" : Err(j);
    }

    public static async Task<bool> BlockAsync(string supportUrl, RmIdentity who, string player, bool on)
    {
        var b = Who(who); b["player"] = player; b["on"] = on;
        return Ok(await PostAsync(supportUrl, "block", b));
    }

    public static async Task<List<string>> BlocksAsync(string supportUrl, RmIdentity who)
    {
        var j = await PostAsync(supportUrl, "blocks", Who(who));
        var list = new List<string>();
        if (Ok(j) && j!.Value.TryGetProperty("blocks", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var x in arr.EnumerateArray().Take(500)) if (x.ValueKind == JsonValueKind.String) list.Add(Clean(x.GetString() ?? "", 40));
        return list;
    }
}
