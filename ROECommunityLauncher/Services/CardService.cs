using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>Eine bereinigte Karte der Support-Seite für den Hinweisbereich.</summary>
public sealed record Card(string Id, string Type, IReadOnlyDictionary<string, string> Title, IReadOnlyDictionary<string, string> Text,
    IReadOnlyDictionary<string, string> Button, string Link, string Image, DateTimeOffset From, DateTimeOffset Until, DateTimeOffset? At)
{
    public string TitleText => Pick(Title);
    public string BodyText => Pick(Text);
    public string ButtonText => Pick(Button);

    private static string Pick(IReadOnlyDictionary<string, string> d)
    {
        foreach (var lang in new[] { Loc.Lang, "en", "de" })
            if (d.TryGetValue(lang, out var v)) return v;
        return "";
    }
}

/// <summary>Antwort von api/cards.php. Hours null = die Zeiten der Server-Antwort gelten unverändert.</summary>
public sealed record CardFeed(List<Card> Cards, List<MatchHours>? Hours)
{
    /// <summary>Wann die Antwort geholt wurde (UTC); gesetzt von Laden und Zwischenspeicher.</summary>
    public DateTime At { get; init; }

    /// <summary>Die Zeiten gelten nur, solange die Antwort höchstens einen Tag alt ist.</summary>
    public List<MatchHours>? HoursAt(DateTime utcNow) => utcNow - At <= TimeSpan.FromDays(1) ? Hours : null;
}

/// <summary>
/// Karten der Support-Seite (api/cards.php, öffentlich): Info, Wartung und Event für die Spielen-Seite, dazu optional
/// die Matchmaking-Zeiten. Die letzte gültige Antwort bleibt im Speicher und auf der Festplatte; ein Fehler ändert nichts.
/// </summary>
public static class CardService
{
    private const int MaxBytes = 256 * 1024, MaxImageBytes = 1024 * 1024, MaxCards = 6;
    public const int MaxShown = 2, MaxDismissed = 50;
    private static readonly string[] Types = { "info", "maintenance", "event" };

    private static readonly HttpClient Http = Client(redirects: true, MaxBytes);
    // Bilder ohne Weiterleitung: sonst könnte eine Antwort den Abruf auf einen fremden Server lenken
    private static readonly HttpClient ImageHttp = Client(redirects: false, MaxImageBytes);

    private static HttpClient Client(bool redirects, int max)
    {
        var c = new HttpClient(NetHandler.Create(redirects)) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = max };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("ROECommunityLauncher/" + UpdateService.Current.ToString(3));
        return c;
    }

    public static string CacheFile => Path.Combine(AppPaths.ConfigDir, "cards.cache.json");

    /// <summary>Neue Antwort holen und speichern. null = nicht eingerichtet oder Fehler (dann bleibt der alte Stand).</summary>
    public static async Task<CardFeed?> LoadAsync(string supportUrl)
    {
        if (!ReportService.Community(supportUrl)) return null;
        try
        {
            var url = supportUrl.TrimEnd('/') + "/api/cards.php";
            ActivityLog.Net($"HTTPS {new Uri(url).Host} · cards");
            using var resp = await SupportGate.TrackAsync(() => Http.GetAsync(url));
            if (!resp.IsSuccessStatusCode) return null;
            var json = await resp.Content.ReadAsStringAsync();
            var feed = Parse(json);
            if (feed == null) return null;
            try
            {
                Directory.CreateDirectory(AppPaths.ConfigDir);
                var tmp = CacheFile + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Move(tmp, CacheFile, true);
            }
            catch (Exception ex) { Log.Write("cards cache: " + ex.Message); }
            return feed with { At = DateTime.UtcNow };
        }
        catch (Exception ex) { Log.Write("cards: " + ex.Message); return null; }
    }

    /// <summary>Letzter gespeicherter Stand.</summary>
    public static CardFeed? LoadCache()
    {
        try
        {
            var file = new FileInfo(CacheFile);
            if (!file.Exists || file.Length > MaxBytes) return null;
            return Parse(File.ReadAllText(CacheFile)) is { } feed ? feed with { At = file.LastWriteTimeUtc } : null;
        }
        catch (Exception ex) { Log.Write("cards cache: " + ex.Message); return null; }
    }

    /// <summary>Prüft und bereinigt die Antwort. null = keine gültige Antwort; kaputte Karten werden einzeln übersprungen.</summary>
    public static CardFeed? Parse(string json)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True
                || !root.TryGetProperty("v", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version) || version != 1
                || !root.TryGetProperty("cards", out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
            var cards = new List<Card>();
            var ids = new HashSet<string>();
            foreach (var e in arr.EnumerateArray())
            {
                if (cards.Count >= MaxCards) break;
                if (e.ValueKind != JsonValueKind.Object) continue;
                var id = Str(e, "id");
                var type = Str(e, "type");
                if (!Regex.IsMatch(id, "^[A-Za-z0-9._-]{1,64}$") || !Types.Contains(type)) continue;
                if (Unix(e, "from") is not { } from || Unix(e, "until") is not { } until || until <= from) continue;
                var title = Texts(e, "title", 80);
                if (title.Count == 0 || !ids.Add(id)) continue;
                var link = Str(e, "link");
                cards.Add(new Card(id, type, title, Texts(e, "text", 200), Texts(e, "button", 24),
                    LinkAllowed(link) ? link : "", Str(e, "image"), from, until, Unix(e, "at")));
            }
            var hours = root.TryGetProperty("hours", out var h) && h.ValueKind == JsonValueKind.Array ? LeaderboardService.ParseHours(root) : null;
            return new CardFeed(cards, hours);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return null; }
    }

    private static string Str(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static DateTimeOffset? Unix(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) && n is > 0 and < 100_000_000_000
            ? DateTimeOffset.FromUnixTimeSeconds(n) : null;

    private static Dictionary<string, string> Texts(JsonElement e, string k, int max)
    {
        var result = new Dictionary<string, string>();
        if (!e.TryGetProperty(k, out var o) || o.ValueKind != JsonValueKind.Object) return result;
        foreach (var p in o.EnumerateObject())
        {
            if (!Regex.IsMatch(p.Name, "^[a-z]{2}$") || p.Value.ValueKind != JsonValueKind.String) continue;
            var t = new string((p.Value.GetString() ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
            if (t.Length > max) t = t[..max];
            if (t != "") result[p.Name] = t;
        }
        return result;
    }

    /// <summary>https ohne Benutzerangaben, Standardport. null = nicht erlaubt.</summary>
    private static Uri? Https(string? link)
    {
        if (string.IsNullOrEmpty(link) || link.Length > 500 || link.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\')) return null;
        if (!link.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || link[8..].Split('/', '?', '#')[0].Contains('@')) return null;
        return Uri.TryCreate(link, UriKind.Absolute, out var u) && u.UserInfo == "" && u.IsDefaultPort ? u : null;
    }

    /// <summary>Erlaubte Ziele für den Knopf einer Karte, unabhängig davon, was der Server prüft.</summary>
    public static bool LinkAllowed(string? link)
    {
        if (Https(link) is not { } u) return false;
        if (u.Host is "roelauncher.com" or "www.roelauncher.com" or "roe-os.de" or "discord.gg" or "discord.com" or "twitch.tv" or "www.twitch.tv")
            return true;
        if (u.Host != "github.com") return false;
        var path = u.AbsolutePath;   // schon normalisiert ("..")
        if (path.Contains("..") || path.Contains("%2e", StringComparison.OrdinalIgnoreCase) || path.Contains("%2f", StringComparison.OrdinalIgnoreCase)
            || path.Contains("%5c", StringComparison.OrdinalIgnoreCase)) return false;
        return path.StartsWith("/vo1dcreation/", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/mschnati/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Kartenbilder nur vom Rechner der Support-Seite selbst.</summary>
    public static bool ImageAllowed(string? image, string? supportUrl) =>
        Https(image) is { } u && Uri.TryCreate(supportUrl, UriKind.Absolute, out var s) && u.Host == s.Host;

    /// <summary>Jetzt sichtbare Karten: Zeitraum nach der Uhr, nicht geschlossene, Wartung zuerst, höchstens zwei.</summary>
    public static List<Card> Active(IEnumerable<Card> cards, DateTimeOffset now, ICollection<string> dismissed) =>
        cards.Where(c => c.From <= now && now < c.Until && c.TitleText != "" && (c.Type == "maintenance" || !dismissed.Contains(c.Id)))
            .OrderBy(c => c.Type != "maintenance").Take(MaxShown).ToList();

    /// <summary>Alles Sichtbare einer Kartenzeile außer dem Countdown: nur wenn sich das ändert, wird sie neu gebaut.</summary>
    public static string RowKey(Card c, string language, bool hasImage) =>
        string.Join("\u001f", language, c.Id, c.Type, c.TitleText, c.BodyText, c.ButtonText, c.Link, c.Image, hasImage);

    /// <summary>Geschlossene Karte merken; ab 50 fällt die älteste heraus.</summary>
    public static void Dismiss(List<string> dismissed, string id)
    {
        dismissed.Remove(id);
        dismissed.Add(id);
        while (dismissed.Count > MaxDismissed) dismissed.RemoveAt(0);
    }

    /// <summary>Vorschaubild laden (höchstens 1 MB, PNG/JPEG, außerhalb des Oberflächen-Threads). null bei Fehler.</summary>
    public static async Task<ImageSource?> LoadImageAsync(string source, string supportUrl)
    {
        if (!ImageAllowed(source, supportUrl)) return null;
        try
        {
            ActivityLog.Net($"HTTPS {new Uri(source).Host} · card image {Path.GetFileName(new Uri(source).AbsolutePath)}");
            using var resp = await SupportGate.TrackAsync(() => ImageHttp.GetAsync(source));
            if (resp.StatusCode != HttpStatusCode.OK) return null;
            var data = await resp.Content.ReadAsByteArrayAsync();
            bool png = data.Length > 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47;
            bool jpeg = data.Length > 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;
            if (data.Length > MaxImageBytes || !(png || jpeg)) return null;
            return await Task.Run(() =>
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.DecodePixelWidth = 160;
                img.StreamSource = new MemoryStream(data);
                img.EndInit();
                img.Freeze();
                return (ImageSource)img;
            });
        }
        catch (Exception ex) { Log.Write("card image: " + ex.Message); return null; }
    }
}
