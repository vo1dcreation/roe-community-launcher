using System.Globalization;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ROECommunityLauncher.Models;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

public enum NewsSource { Online, Cache, Local }

/// <summary>Bereinigter, anzeigefertiger News-Eintrag.</summary>
public sealed record NewsEntry(string Id, string Type, DateTime Date, DateTime? Until, bool Pinned,
    IReadOnlyDictionary<string, string> Title, IReadOnlyDictionary<string, string> Text, string Link, string Image,
    DateTimeOffset? Start = null, DateTimeOffset? End = null)
{
    public string TitleText => Pick(Title);
    public string BodyText => Pick(Text);

    private static string Pick(IReadOnlyDictionary<string, string> d)
    {
        foreach (var lang in new[] { Loc.Lang, "en", "de" })
            if (d.TryGetValue(lang, out var v) && v.Trim() != "") return v;
        return d.Values.FirstOrDefault(v => v.Trim() != "") ?? "";
    }
}

/// <summary>
/// News-Feed: eine JSON-Datei per HTTPS (z. B. aus dem GitHub-Repository), sonst der letzte Stand aus dem Cache,
/// sonst die mitgelieferte Config\news.json. Angezeigt wird nur Text; Links nur https und nur auf Klick.
/// </summary>
public static class NewsService
{
    private const int MaxBytes = 256 * 1024, MaxItems = 50, MaxImageBytes = 2 * 1024 * 1024;
    private static readonly string[] Types = { "event", "patch", "maintenance", "info" };
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = MaxBytes };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"ROECommunityLauncher/{UpdateService.Current.ToString(3)}");
        return c;
    }

    public static string CacheFile => Path.Combine(AppPaths.ConfigDir, "news.cache.json");
    public static string ImageCacheDir => Path.Combine(AppPaths.ConfigDir, "news-images");
    private static readonly HttpClient ImageHttp = new(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = MaxImageBytes };

    public static bool Configured(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps;

    public static async Task<(List<NewsEntry> Items, NewsSource Source, DateTime Stamp)> LoadAsync(string url, CancellationToken ct = default)
    {
        if (Configured(url))
        {
            try
            {
                ActivityLog.Net($"HTTPS {new Uri(url).Host} · news feed");
                var json = await Http.GetStringAsync(url, ct);
                var baseUri = new Uri(url);
                var items = Parse(json, baseUri, null); // erst prüfen, dann cachen
                try
                {
                    Directory.CreateDirectory(AppPaths.ConfigDir);
                    File.WriteAllText(CacheFile, json, new UTF8Encoding(false));
                }
                catch (Exception ex) { Log.Write("news cache: " + ex.Message); }
                return (items, NewsSource.Online, DateTime.Now);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { Log.Write("news feed: " + ex.Message); }

            try
            {
                if (File.Exists(CacheFile))
                    return (Parse(File.ReadAllText(CacheFile), new Uri(url), null), NewsSource.Cache, File.GetLastWriteTime(CacheFile));
            }
            catch (Exception ex) { Log.Write("news cache: " + ex.Message); }
        }

        try
        {
            var p = AppPaths.Bundled("news.json");
            if (File.Exists(p)) return (Parse(File.ReadAllText(p), null, Path.GetDirectoryName(p)), NewsSource.Local, File.GetLastWriteTime(p));
        }
        catch (Exception ex) { Log.Write("news.json: " + ex.Message); }
        return (new List<NewsEntry>(), NewsSource.Local, DateTime.Now);
    }

    /// <summary>Prüft und bereinigt den Feed. Ungültige Einträge werden übersprungen, nicht der ganze Feed.</summary>
    public static List<NewsEntry> Parse(string json, Uri? baseUri, string? localDir)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes) throw new InvalidDataException("news feed too large");
        var feed = JsonSerializer.Deserialize<NewsFeed>(json, Json.Options) ?? new NewsFeed();
        var today = DateTime.Today;
        var list = new List<NewsEntry>();
        var ids = new HashSet<string>();
        foreach (var it in feed.Items ?? new List<NewsItem>())
        {
            if (it == null || !Regex.IsMatch(it.Id ?? "", "^[A-Za-z0-9._-]{1,64}$") || !ids.Add(it.Id!)) continue;
            if (!DateTime.TryParseExact(it.Date ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
            DateTime? until = DateTime.TryParseExact(it.Until ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var u) ? u : null;
            if (date > today || (until != null && until < today)) continue; // geplant oder abgelaufen
            var title = Clean(it.Title, 120);
            if (title.Count == 0) continue;
            var link = (it.Link ?? "").Trim();
            if (link.Length > 300 || !(Uri.TryCreate(link, UriKind.Absolute, out var lu) && lu.Scheme == Uri.UriSchemeHttps)) link = "";
            var type = Types.Contains((it.Type ?? "").ToLowerInvariant()) ? it.Type!.ToLowerInvariant() : "info";
            var start = ParseWhen(it.Start);
            DateTimeOffset? end = start == null ? null : ParseWhen(it.End) is { } ev && ev > start ? ev : start.Value.AddHours(3);
            list.Add(new NewsEntry(it.Id!, type, date, until, it.Pinned, title, Clean(it.Text, 4000), link, ResolveImage(it.Image, baseUri, localDir), start, end));
            if (list.Count >= MaxItems) break;
        }
        return list.OrderByDescending(n => n.Pinned).ThenByDescending(n => n.Date).ToList();
    }

    private static readonly string[] WithZone = { "yyyy-MM-dd'T'HH:mmzzz", "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd HH:mmzzz" };
    private static readonly string[] WithoutZone = { "yyyy-MM-dd HH:mm", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss" };

    /// <summary>
    /// Event-Zeit: mit Zeitzone (z. B. "2026-12-05T20:00+01:00") oder ohne – dann deutsche Zeit (Sommer-/Winterzeit automatisch).
    /// Angezeigt wird sie später in der Ortszeit des Spielers.
    /// </summary>
    public static DateTimeOffset? ParseWhen(string? text)
    {
        var t = (text ?? "").Trim();
        if (t == "" || t.Length > 40) return null;
        if (DateTimeOffset.TryParseExact(t, WithZone, CultureInfo.InvariantCulture, DateTimeStyles.None, out var z)) return z;
        if (!DateTime.TryParseExact(t, WithoutZone, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) return null;
        var tz = GermanTime();
        return new DateTimeOffset(local, tz.GetUtcOffset(local));
    }

    private static TimeZoneInfo GermanTime()
    {
        foreach (var id in new[] { "W. Europe Standard Time", "Europe/Berlin" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
        return TimeZoneInfo.CreateCustomTimeZone("CET", TimeSpan.FromHours(1), "CET", "CET");
    }

    /// <summary>
    /// Titelbild nur relativ zum Feed und nur aus dessen Ordner (keine fremden Server, kein "..").
    /// Ergebnis: https-Adresse, lokaler Pfad oder "".
    /// </summary>
    private static string ResolveImage(string? image, Uri? baseUri, string? localDir)
    {
        var rel = (image ?? "").Trim().Replace('\\', '/');
        if (!Regex.IsMatch(rel, @"^[A-Za-z0-9_-][A-Za-z0-9._/-]{0,119}$") || rel.Contains("..") || rel.Contains("//")) return "";
        if (!Regex.IsMatch(rel, @"\.(jpe?g|png)$", RegexOptions.IgnoreCase)) return "";
        try
        {
            if (baseUri != null)
            {
                var u = new Uri(baseUri, rel);
                var folder = baseUri.AbsoluteUri[..(baseUri.AbsoluteUri.LastIndexOf('/') + 1)];
                return u.Scheme == Uri.UriSchemeHttps && u.AbsoluteUri.StartsWith(folder, StringComparison.Ordinal) ? u.AbsoluteUri : "";
            }
            if (localDir != null)
            {
                var root = Path.GetFullPath(localDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                var full = Path.GetFullPath(Path.Combine(root, rel));
                return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? full : "";
            }
        }
        catch { }
        return "";
    }

    private static bool IsImage(byte[] b) =>
        (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) || // PNG
        (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF);                    // JPEG

    /// <summary>Titelbild laden: online mit Zwischenspeicher (für offline), sonst aus dem Cache bzw. lokal. null bei Fehler.</summary>
    public static async Task<ImageSource?> LoadImageAsync(string source)
    {
        if (source == "") return null;
        byte[]? data = null;
        try
        {
            if (source.StartsWith("https://", StringComparison.Ordinal))
            {
                var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)))[..20].ToLowerInvariant() + ".img";
                var cache = Path.Combine(ImageCacheDir, name);
                if (File.Exists(cache) && (DateTime.Now - File.GetLastWriteTime(cache)).TotalHours < 24)
                    data = await File.ReadAllBytesAsync(cache);
                else
                {
                    try
                    {
                        ActivityLog.Net($"HTTPS {new Uri(source).Host} · news image {Path.GetFileName(new Uri(source).AbsolutePath)}");
                        var fresh = await ImageHttp.GetByteArrayAsync(source);
                        if (IsImage(fresh))
                        {
                            data = fresh;
                            Directory.CreateDirectory(ImageCacheDir);
                            await File.WriteAllBytesAsync(cache, fresh);
                        }
                    }
                    catch (Exception ex) { Log.Write("news image: " + ex.Message); }
                    if (data == null && File.Exists(cache)) data = await File.ReadAllBytesAsync(cache);
                }
            }
            else if (File.Exists(source) && new FileInfo(source).Length <= MaxImageBytes)
                data = await File.ReadAllBytesAsync(source);

            if (data == null || data.Length > MaxImageBytes || !IsImage(data)) return null;
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.DecodePixelWidth = 1100;
            img.StreamSource = new MemoryStream(data);
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch (Exception ex) { Log.Write("news image decode: " + ex.Message); return null; }
    }

    /// <summary>Alte Bilder aus dem Zwischenspeicher entfernen (älter als 90 Tage).</summary>
    public static void CleanImageCache()
    {
        try
        {
            if (!Directory.Exists(ImageCacheDir)) return;
            foreach (var f in Directory.EnumerateFiles(ImageCacheDir, "*.img"))
                if ((DateTime.Now - File.GetLastWriteTime(f)).TotalDays > 90) File.Delete(f);
        }
        catch { }
    }

    private static Dictionary<string, string> Clean(Dictionary<string, string>? texts, int max)
    {
        var result = new Dictionary<string, string>();
        foreach (var (lang, value) in texts ?? new Dictionary<string, string>())
        {
            if (!Regex.IsMatch(lang ?? "", "^[a-z]{2}$") || value == null) continue;
            // Steuerzeichen entfernen, Zeilenumbrüche behalten
            var t = new string(value.Where(c => c == '\n' || !char.IsControl(c)).ToArray()).Trim();
            if (t.Length > max) t = t[..max] + "…";
            if (t != "") result[lang!] = t;
        }
        return result;
    }
}
