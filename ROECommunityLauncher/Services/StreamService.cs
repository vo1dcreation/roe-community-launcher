using System.ComponentModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>Ein Twitch-Livestream für die Anzeige (Vorschaubild wird nachgeladen).</summary>
public sealed class LiveStream : INotifyPropertyChanged
{
    public string Login { get; init; } = "";
    public string Name { get; init; } = "";
    public string Title { get; init; } = "";
    public int Viewers { get; init; }
    public string Lang { get; init; } = "";
    public DateTimeOffset? Started { get; init; }
    public string ThumbUrl { get; init; } = "";

    public string Url => $"https://www.twitch.tv/{Login}";
    public string ViewersText => Loc.T("streams_viewers", Viewers.ToString("N0"));
    public string LiveText => Loc.T("streams_live");
    public string Meta => string.Join(" · ", new[]
    {
        Lang == "" ? "" : Lang.ToUpperInvariant(),
        Started is { } s ? Loc.T("streams_since", s.ToLocalTime().ToString("t")) : ""
    }.Where(x => x != ""));

    private ImageSource? _thumb;
    public ImageSource? Thumb { get => _thumb; set { _thumb = value; PropertyChanged?.Invoke(this, new(nameof(Thumb))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>
/// Twitch-Livestreams „Ring of Elysium“. Liste und Vorschaubilder kommen ausschließlich von der Support-Seite
/// (api/streams.php, die Twitch serverseitig abfragt) – der Launcher verbindet sich nicht mit Twitch.
/// </summary>
public static class StreamService
{
    private const int MaxFeedBytes = 256 * 1024, MaxThumbBytes = 1024 * 1024;
    private static readonly HttpClient Http = new(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = MaxThumbBytes };
    private static readonly Dictionary<string, ImageSource> ThumbCache = new();

    static StreamService() => Http.DefaultRequestHeaders.UserAgent.ParseAdd($"ROECommunityLauncher/{UpdateService.Current.ToString(3)}");

    /// <summary>Adresse der Liste: {supportUrl}/api/streams.php (nur HTTPS). null = aus.</summary>
    public static string? FeedUrl(string? supportUrl) =>
        ReportService.Community(supportUrl) ? supportUrl!.TrimEnd('/') + "/api/streams.php" : null;

    /// <summary>Liste holen. null bei Fehler (dann bleibt die bisherige Anzeige).</summary>
    public static async Task<List<LiveStream>?> FetchAsync(string feedUrl, bool user = false)
    {
        if (!user && SupportGate.Closed) return null;
        try
        {
            var feed = new Uri(feedUrl);
            ActivityLog.Net($"HTTPS {feed.Host} · Twitch live streams");
            using var resp = await SupportGate.TrackAsync(() => Http.GetAsync(feed, HttpCompletionOption.ResponseHeadersRead));
            if (!resp.IsSuccessStatusCode) return null;
            if (resp.Content.Headers.ContentLength > MaxFeedBytes) return null;
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            if (bytes.Length > MaxFeedBytes) return null;
            using var doc = JsonDocument.Parse(bytes);
            var root = doc.RootElement;
            if (!root.TryGetProperty("streams", out var arr) || arr.ValueKind != JsonValueKind.Array) return new();
            // Bilder nur aus dem Ordner der Support-Seite (die Seite liegt im Stamm von roelauncher.com: …/cache/twitch/…)
            var siteRoot = new Uri(feed, "../");
            var list = new List<LiveStream>();
            foreach (var s in arr.EnumerateArray().Take(100))
            {
                string Str(string k, int max) => s.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String
                    ? new string((v.GetString() ?? "").Where(c => !char.IsControl(c)).Take(max).ToArray()).Trim() : "";
                var login = Str("login", 25);
                if (!Regex.IsMatch(login, "^[a-z0-9_]{2,25}$")) continue;
                var thumb = Str("thumb", 120);
                var thumbUrl = "";
                if (Regex.IsMatch(thumb, @"^cache/twitch/[a-z0-9_]{2,25}\.jpg(\?v=\d{1,12})?$"))
                {
                    var u = new Uri(siteRoot, thumb);
                    if (u.Scheme == Uri.UriSchemeHttps && u.Host == feed.Host) thumbUrl = u.AbsoluteUri;
                }
                DateTimeOffset? started = DateTimeOffset.TryParse(Str("started", 30), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var st) ? st : null;
                list.Add(new LiveStream
                {
                    Login = login,
                    Name = Str("name", 40) is { Length: > 0 } n ? n : login,
                    Title = Str("title", 140),
                    Viewers = s.TryGetProperty("viewers", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var vi) ? Math.Max(0, vi) : 0,
                    Lang = Regex.IsMatch(Str("lang", 5), "^[a-z]{2}(-[a-z]{2})?$") ? Str("lang", 5) : "",
                    Started = started,
                    ThumbUrl = thumbUrl
                });
            }
            return list.OrderByDescending(x => x.Viewers).ToList();
        }
        catch (Exception ex) { Log.Write("streams: " + ex.Message); return null; }
    }

    /// <summary>Vorschaubild (JPEG, max. 1 MB) laden; im Speicher zwischengespeichert, solange die Adresse gleich bleibt.</summary>
    public static async Task<ImageSource?> LoadThumbAsync(string url)
    {
        if (url == "") return null;
        if (ThumbCache.TryGetValue(url, out var cached)) return cached;
        if (SupportGate.Closed) return null;
        try
        {
            var data = await SupportGate.TrackAsync(() => Http.GetByteArrayAsync(url));
            if (data.Length > MaxThumbBytes || data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8 || data[2] != 0xFF) return null;
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.DecodePixelWidth = 440;
            img.StreamSource = new MemoryStream(data);
            img.EndInit();
            img.Freeze();
            if (ThumbCache.Count > 200) ThumbCache.Clear();
            ThumbCache[url] = img;
            return img;
        }
        catch (Exception ex) { Log.Write("stream thumb: " + ex.Message); return null; }
    }
}
