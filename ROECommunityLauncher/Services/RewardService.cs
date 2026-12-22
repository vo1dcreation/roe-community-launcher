using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>Eine Belohnung aus dem Katalog der Support-Seite (Abzeichen oder exklusives Titelbild).</summary>
public sealed record Reward(string Id, string Kind, int Order, string Title, string Hint, string Image, string Version);

/// <summary>Ein Abzeichen im Profil eines Spielers.</summary>
public sealed record PlayerBadge(string Id, string Note, DateTime? At);

/// <summary>
/// Belohnungen (api/rewards.php): Katalog mit Namen und Hinweisen in der Sprache des Launchers, Bilder von der
/// Support-Seite. Bilder werden einmal geladen und unter %AppData%\ROECommunityStarter\rewards zwischengespeichert.
/// Vergeben werden Belohnungen nur vom Team im Backend; der Server prüft beim Speichern, ob ein Titelbild freigeschaltet ist.
/// </summary>
public static class RewardService
{
    private static readonly HttpClient Http = new(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly Regex IdRx = new("^rw_[a-z0-9_]{1,56}$", RegexOptions.Compiled);
    private static readonly Regex PathRx = new("^assets/rewards/[a-z0-9_\\-]{1,80}\\.(png|jpg)$", RegexOptions.Compiled);
    private static Dictionary<string, Reward> _catalog = new();
    private static string _json = "", _lang = "";
    private static DateTime _loaded = DateTime.MinValue;
    private static Task? _loading;
    private static string _base = "";
    private static readonly Dictionary<string, ImageSource?> Images = new();
    private static readonly Dictionary<string, Task> Downloads = new();

    static RewardService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("ROECommunityLauncher/" + UpdateService.Current.ToString(3));
        Http.DefaultRequestHeaders.Add("X-RoE-Launcher", UpdateService.Current.ToString(3));
    }

    private static string CacheDir => Path.Combine(AppPaths.ConfigDir, "rewards");

    public static bool IsReward(string id) => IdRx.IsMatch(id);

    /// <summary>Katalog in der aktuellen Sprache (nach Sprachwechsel aus der gemerkten Antwort neu aufgelöst).</summary>
    private static Dictionary<string, Reward> Catalog
    {
        get { if (_json != "" && _lang != Loc.Lang) Parse(_json); return _catalog; }
    }

    public static Reward? Get(string id) => Catalog.TryGetValue(id, out var r) ? r : null;

    public static IEnumerable<Reward> Banners => Catalog.Values.Where(r => r.Kind == "banner").OrderBy(r => r.Order);
    public static IEnumerable<Reward> Avatars => Catalog.Values.Where(r => r.Kind == "avatar").OrderBy(r => r.Order);

    /// <summary>Katalog laden (höchstens alle 30 Minuten neu).</summary>
    public static Task LoadAsync(string? supportUrl)
    {
        if (supportUrl == null || !ReportService.Community(supportUrl)) return Task.CompletedTask;
        _base = supportUrl.TrimEnd('/');
        if (DateTime.UtcNow - _loaded < TimeSpan.FromMinutes(30)) return Task.CompletedTask;
        return _loading ??= LoadCoreAsync();
    }

    private static async Task LoadCoreAsync()
    {
        try
        {
            var url = _base + "/api/rewards.php";
            ActivityLog.Net($"HTTPS {new Uri(url).Host} · rewards");
            var text = await SupportGate.TrackAsync(() => Http.GetStringAsync(url));
            if (text.Length > 256 * 1024) return;
            if (!Parse(text)) return;
            _json = text;
            _loaded = DateTime.UtcNow;
        }
        catch (Exception ex) { Log.Write("rewards: " + ex.Message); }
        finally { _loading = null; }
    }

    private static bool Parse(string text)
    {
        using var doc = JsonDocument.Parse(text);
        if (!doc.RootElement.TryGetProperty("rewards", out var arr) || arr.ValueKind != JsonValueKind.Array) return false;
        var list = new Dictionary<string, Reward>();
        foreach (var r in arr.EnumerateArray().Take(200))
        {
            var id = Str(r, "id");
            var kind = Str(r, "kind");
            var image = Str(r, "image");
            if (!IdRx.IsMatch(id) || kind is not ("badge" or "banner" or "avatar") || !PathRx.IsMatch(image)) continue;
            list[id] = new Reward(id, kind, r.TryGetProperty("order", out var o) && o.ValueKind == JsonValueKind.Number && o.TryGetInt32(out var n) ? n : 100,
                Local(r, "title", 60), Local(r, "hint", 200), image, Regex.Replace(Str(r, "v"), "[^0-9]", ""));
        }
        _catalog = list;
        _lang = Loc.Lang;
        return true;
    }

    private static string Str(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>Text in der Sprache des Launchers, sonst Englisch.</summary>
    private static string Local(JsonElement e, string k, int max)
    {
        if (!e.TryGetProperty(k, out var o) || o.ValueKind != JsonValueKind.Object) return "";
        var s = Str(o, Loc.Lang);
        if (s == "") s = Str(o, "en");
        return new string(s.Where(c => !char.IsControl(c) && !(c >= '‪' && c <= '‮') && !(c >= '⁦' && c <= '⁩')).Take(max).ToArray());
    }

    /// <summary>Bild, falls schon geladen (sonst null; PrepareAsync lädt es).</summary>
    public static ImageSource? Image(string id, bool thumb = false)
    {
        var key = id + (thumb ? "|t" : "");
        if (Images.TryGetValue(key, out var img)) return img;
        if (Get(id) is not { } r) return null;
        var file = FileFor(r);
        if (!File.Exists(file)) return null;
        try
        {
            using var fs = File.OpenRead(file);   // Datenstrom statt Adresse: Datei bleibt nach einem Fehler löschbar
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = fs;
            bmp.DecodePixelWidth = r.Kind == "banner" ? (thumb ? 520 : 1600) : r.Kind == "avatar" ? 256 : 128;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            img = bmp;
        }
        catch (Exception ex)
        {
            Log.Write("reward image: " + ex.Message); img = null;
            // Nicht dekodierbare Datei löschen, damit sie neu geladen wird (nicht bei Zugriffsfehlern)
            if (ex is not (IOException or UnauthorizedAccessException)) { try { File.Delete(file); } catch { } }
        }
        return Images[key] = img;
    }

    private static string FileFor(Reward r) => Path.Combine(CacheDir, $"{r.Id}-{r.Version}{Path.GetExtension(r.Image)}");

    /// <summary>Katalog und die Bilder der angegebenen Belohnungen bereitstellen (wartet höchstens ein paar Sekunden).</summary>
    public static async Task PrepareAsync(string? supportUrl, IEnumerable<string> ids)
    {
        await LoadAsync(supportUrl);
        var tasks = ids.Where(IsReward).Distinct().Select(id => Get(id)).Where(r => r != null && !File.Exists(FileFor(r)))
                       .Select(r => Download(r!)).ToList();
        if (tasks.Count > 0) await Task.WhenAny(Task.WhenAll(tasks), Task.Delay(TimeSpan.FromSeconds(6)));
    }

    /// <summary>Katalog und alle exklusiven Avatare (für die Auswahl).</summary>
    public static async Task PrepareAvatarsAsync(string? supportUrl)
    {
        await LoadAsync(supportUrl);
        await PrepareAsync(supportUrl, Avatars.Select(a => a.Id).ToList());
    }

    /// <summary>Katalog und alle exklusiven Titelbilder (für die Auswahl).</summary>
    public static async Task PrepareBannersAsync(string? supportUrl)
    {
        await LoadAsync(supportUrl);
        await PrepareAsync(supportUrl, Banners.Select(b => b.Id).ToList());
    }

    private static Task Download(Reward r)
    {
        if (Downloads.TryGetValue(r.Id, out var t)) return t;
        return Downloads[r.Id] = DownloadCoreAsync(r);
    }

    private static async Task DownloadCoreAsync(Reward r)
    {
        try
        {
            var url = $"{_base}/{r.Image}?v={r.Version}";
            ActivityLog.Net($"HTTPS {new Uri(url).Host} · reward image");
            using var resp = await SupportGate.TrackAsync(() => Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead));
            if (!resp.IsSuccessStatusCode || resp.Content.Headers.ContentLength > 1024 * 1024) return;
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            if (bytes.Length > 1024 * 1024) return;
            // Nur echte PNG- oder JPEG-Dateien ablegen (Signatur am Anfang)
            if (!bytes.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) && !bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
            {
                Log.Write("reward download: not an image: " + r.Id);
                return;
            }
            Directory.CreateDirectory(CacheDir);
            var tmp = Path.Combine(CacheDir, r.Id + ".tmp");
            await File.WriteAllBytesAsync(tmp, bytes);
            foreach (var old in Directory.GetFiles(CacheDir, r.Id + "-*")) { try { File.Delete(old); } catch { } }
            File.Move(tmp, FileFor(r), true);
            Images.Remove(r.Id); Images.Remove(r.Id + "|t");
        }
        catch (Exception ex) { Log.Write("reward download: " + ex.Message); }
        finally { Downloads.Remove(r.Id); }
    }
}
