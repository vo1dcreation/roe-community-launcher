using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ROECommunityLauncher.Models;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

public enum NewsSource { Online, Cache, Local }

/// <summary>Bereinigter, anzeigefertiger News-Eintrag.</summary>
public sealed record NewsEntry(string Id, string Type, DateTime Date, DateTime? Until, bool Pinned,
    IReadOnlyDictionary<string, string> Title, IReadOnlyDictionary<string, string> Text, string Link)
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
    private const int MaxBytes = 256 * 1024, MaxItems = 50;
    private static readonly string[] Types = { "event", "patch", "maintenance", "info" };
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = MaxBytes };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"ROECommunityLauncher/{UpdateService.Current.ToString(3)}");
        return c;
    }

    public static string CacheFile => Path.Combine(AppPaths.ConfigDir, "news.cache.json");

    public static bool Configured(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps;

    public static async Task<(List<NewsEntry> Items, NewsSource Source, DateTime Stamp)> LoadAsync(string url, CancellationToken ct = default)
    {
        if (Configured(url))
        {
            try
            {
                ActivityLog.Net($"HTTPS {new Uri(url).Host} · news feed");
                var json = await Http.GetStringAsync(url, ct);
                var items = Parse(json); // erst prüfen, dann cachen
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
                    return (Parse(File.ReadAllText(CacheFile)), NewsSource.Cache, File.GetLastWriteTime(CacheFile));
            }
            catch (Exception ex) { Log.Write("news cache: " + ex.Message); }
        }

        try
        {
            var p = AppPaths.Bundled("news.json");
            if (File.Exists(p)) return (Parse(File.ReadAllText(p)), NewsSource.Local, File.GetLastWriteTime(p));
        }
        catch (Exception ex) { Log.Write("news.json: " + ex.Message); }
        return (new List<NewsEntry>(), NewsSource.Local, DateTime.Now);
    }

    /// <summary>Prüft und bereinigt den Feed. Ungültige Einträge werden übersprungen, nicht der ganze Feed.</summary>
    public static List<NewsEntry> Parse(string json)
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
            list.Add(new NewsEntry(it.Id!, type, date, until, it.Pinned, title, Clean(it.Text, 4000), link));
            if (list.Count >= MaxItems) break;
        }
        return list.OrderByDescending(n => n.Pinned).ThenByDescending(n => n.Date).ToList();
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
