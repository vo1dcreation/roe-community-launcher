using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Avatare der Spieler. Die Bilder stecken im Launcher (Assets/Avatars); die Support-Seite (api/avatar.php) merkt sich
/// nur, wer welches Bild gewählt hat, oder eine verknüpfte Discord-Bildadresse. Gesendet werden Servername, Spielernamen,
/// beim Ändern die Avatar-ID und ein Fingerabdruck (SHA-256 aus festem Präfix, Server und Kontoschlüssel); der
/// Kontoschlüssel selbst verlässt den PC nie. Ohne eigene Wahl: ein fester Avatar aus dem Spielernamen.
/// </summary>
public sealed class AvatarService
{
    public static readonly string[] Ids =
    {
        "neon_visier", "schiel_schleim", "hornkobold", "minzgeist", "chaos_alien", "glitch_schaedel",
        "raumfahrer", "feuergeist", "pilzhueter", "einaugen_narr", "eisritter", "sonnenroboter", "pixelphantom",
        "robo_oktopus", "mutantenfrosch", "blitz_ninja", "marshmallow_geist", "kristallwolf", "goblin_mechaniker",
        "wolkenengel", "aufzieh_ente", "glitch_tv", "schattenkoenigin", "axolotl_pilot"
    };

    private sealed class Entry { public string Id = ""; public string Discord = ""; public bool DiscordLinked; public DateTime At; }

    private static readonly HttpClient Http = new(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly Dictionary<string, ImageSource> Builtin = new();
    private readonly Dictionary<string, Entry> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource?> _discordImages = new();
    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _supportUrl;
    private bool _fetching;
    private readonly Dictionary<string, DateTime> _discordTriedAt = new();
    private readonly Dictionary<string, DateTime> _rewardTriedAt = new();
    private DateTime _blockedUntil = DateTime.MinValue;

    /// <summary>Neue Daten oder Bilder: Ansichten neu zeichnen.</summary>
    public event Action? Changed;
    public bool DiscordAvailable { get; private set; }

    static AvatarService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("ROECommunityLauncher/" + UpdateService.Current.ToString(3));
        Http.DefaultRequestHeaders.Add("X-RoE-Launcher", UpdateService.Current.ToString(3));
    }

    public AvatarService(string supportUrl) => _supportUrl = supportUrl.TrimEnd('/');

    private bool Enabled => ReportService.Community(_supportUrl);

    /// <summary>Servername wie auf der Support-Seite: klein, ohne Port 8001.</summary>
    public static string ServerKey(string address) => System.Text.RegularExpressions.Regex.Replace(address.Trim().ToLowerInvariant(), ":8001$", "");

    private static string Key(string server, string name) => ServerKey(server) + "|" + name.Trim().ToLowerInvariant();

    public static string Fingerprint(string server, string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("roe-community-avatar-v1|" + ServerKey(server) + "|" + token))).ToLowerInvariant();

    public static string AutoId(string name)
    {
        var h = SHA256.HashData(Encoding.UTF8.GetBytes(name.Trim().ToLowerInvariant()));
        return Ids[BitConverter.ToUInt32(h, 0) % (uint)Ids.Length];
    }

    public static ImageSource Image(string id)
    {
        // Exklusive Avatare (Belohnungen) kommen von der Support-Seite
        if (RewardService.IsReward(id) && RewardService.Image(id) is { } rw) return rw;
        if (!Ids.Contains(id)) id = Ids[0];
        if (Builtin.TryGetValue(id, out var img)) return img;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri($"pack://application:,,,/Assets/Avatars/{id}.jpg");
        bmp.DecodePixelWidth = 128;
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        return Builtin[id] = bmp;
    }

    /// <summary>Gewählte Avatar-ID (leer = automatisch, „discord“ = Discord-Bild) und ob Discord verknüpft ist, soweit bekannt.</summary>
    public (string Id, bool DiscordLinked) Choice(string server, string name) =>
        _known.TryGetValue(Key(server, name), out var e) ? (e.Discord != "" ? "discord" : e.Id, e.Discord != "" || e.DiscordLinked) : ("", false);

    /// <summary>Bild für einen Spieler; fehlt die Info, wird sie gebündelt nachgeladen (danach Changed).</summary>
    public ImageSource For(string server, string name)
    {
        if (name == "") return Image(Ids[0]);
        var key = Key(server, name);
        if (_known.TryGetValue(key, out var e))
        {
            if (DateTime.UtcNow - e.At > TimeSpan.FromMinutes(10)) Want(server, name);
            if (e.Discord != "")
            {
                if (_discordImages.TryGetValue(e.Discord, out var di)) {
                    if (di != null) return di;
                    if (DateTime.UtcNow - _discordTriedAt.GetValueOrDefault(e.Discord) > TimeSpan.FromMinutes(5)) _ = LoadDiscordAsync(e.Discord);   // fehlgeschlagen: nach 5 Minuten erneut
                }
                else _ = LoadDiscordAsync(e.Discord);
            }
            if (e.Id != "" && RewardService.IsReward(e.Id) && RewardService.Image(e.Id) == null)
            {
                // Bild noch nicht geladen: einmal holen, bis dahin der automatische Avatar
                if (DateTime.UtcNow - _rewardTriedAt.GetValueOrDefault(e.Id) > TimeSpan.FromMinutes(5))   // Fehlschlag: frühestens nach 5 Minuten erneut
                {
                    var rid = e.Id;
                    _rewardTriedAt[rid] = DateTime.UtcNow;
                    _ = RewardService.PrepareAsync(_supportUrl, new[] { rid }).ContinueWith(_ => Changed?.Invoke(), TaskScheduler.Default);
                }
                return Image(AutoId(name));
            }
            if (e.Id != "") return Image(e.Id);
        }
        else Want(server, name);
        return Image(AutoId(name));
    }

    /// <summary>Beim Öffnen eines Profils: schon bekannte Angaben neu abfragen, wenn sie älter als 30 Sekunden sind.</summary>
    public void Recheck(string server, string name)
    {
        if (_known.TryGetValue(Key(server, name), out var e) && DateTime.UtcNow - e.At > TimeSpan.FromSeconds(30)) Want(server, name);
    }

    /// <summary>
    /// Im Spiel umbenannt: das bisherige Bild sofort unter dem neuen Namen zeigen. Ein automatischer Avatar entsteht aus dem
    /// Namen; die Support-Seite trägt beim Umzug das Bild des alten Namens fest ein, deshalb hier genauso.
    /// </summary>
    public void Carry(string server, string oldName, string newName)
    {
        if (!_known.TryGetValue(Key(server, oldName), out var e)) return;
        _known[Key(server, newName)] = new Entry { Id = e.Id != "" || e.Discord != "" ? e.Id : AutoId(oldName), Discord = e.Discord, DiscordLinked = e.DiscordLinked, At = DateTime.UtcNow };
    }

    /// <summary>Neu abfragen, ohne das gezeigte Bild bis dahin wegzunehmen (z. B. nach dem Umzug auf einen neuen Namen).</summary>
    public void Reload(string server, string name) { _blockedUntil = DateTime.MinValue; Want(server, name); }

    private string _wantServer = "";
    private void Want(string server, string name)
    {
        if (!Enabled || DateTime.UtcNow < _blockedUntil) return;
        if (_wantServer != "" && _wantServer != ServerKey(server)) _pending.Clear();
        _wantServer = ServerKey(server);
        if (_pending.Add(name) && !_fetching) _ = FetchSoonAsync();
    }

    private async Task FetchSoonAsync()
    {
        _fetching = true;
        try
        {
            await Task.Delay(400);
            while (_pending.Count > 0)
            {
                if (SupportGate.Closed) { _pending.Clear(); break; }   // später beim Zeichnen erneut vorgemerkt
                var server = _wantServer;
                var names = _pending.Take(100).ToList();
                foreach (var n in names) _pending.Remove(n);
                var json = await PostAsync(new { action = "get", server, names });
                if (json == null || !(json.Value.TryGetProperty("ok", out var okv) && okv.ValueKind == JsonValueKind.True)) { _blockedUntil = DateTime.UtcNow.AddMinutes(2); break; }
                var now = DateTime.UtcNow;
                foreach (var n in names) _known[Key(server, n)] = new Entry { At = now };   // ohne Eintrag: automatisch
                if (json.Value.TryGetProperty("discord", out var dv)) DiscordAvailable = dv.ValueKind == JsonValueKind.True;
                if (json.Value.TryGetProperty("avatars", out var av) && av.ValueKind == JsonValueKind.Object)
                    foreach (var p in av.EnumerateObject())
                    {
                        var e = new Entry { At = now };
                        if (p.Value.TryGetProperty("id", out var id) && id.GetString() is { } s && (Ids.Contains(s) || RewardService.IsReward(s))) e.Id = s;
                        if (p.Value.TryGetProperty("discord", out var d) && d.GetString() is { } u && u.StartsWith("https://cdn.discordapp.com/avatars/", StringComparison.Ordinal)) e.Discord = u;
                        if (p.Value.TryGetProperty("discord_linked", out var dl) && dl.ValueKind == JsonValueKind.True) e.DiscordLinked = true;
                        _known[Key(server, p.Name)] = e;
                    }
                Changed?.Invoke();
            }
        }
        catch (Exception ex) { Log.Write("avatars: " + ex.Message); _blockedUntil = DateTime.UtcNow.AddMinutes(2); }
        finally { _fetching = false; }
    }

    private async Task LoadDiscordAsync(string url)
    {
        _discordImages[url] = null;   // läuft bzw. fehlgeschlagen: bis dahin das eingebaute Bild
        _discordTriedAt[url] = DateTime.UtcNow;
        try
        {
            ActivityLog.Net("HTTPS cdn.discordapp.com · Discord avatar");
            using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            if (!resp.IsSuccessStatusCode || resp.Content.Headers.ContentLength > 512 * 1024) return;
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            if (bytes.Length > 512 * 1024) return;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = new MemoryStream(bytes);
            bmp.DecodePixelWidth = 128;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            _discordImages[url] = bmp;
            Changed?.Invoke();
        }
        catch (Exception ex) { Log.Write("discord avatar: " + ex.Message); }
    }

    /// <summary>Eigenen Avatar setzen ("" = automatisch, "discord" = Discord-Bild). Liefert eine Fehlermeldung oder "".</summary>
    public async Task<string> SetAsync(string server, string name, string token, string avatar)
    {
        var json = await PostAsync(new { action = "set", server = ServerKey(server), name, owner = Fingerprint(server, token), avatar });
        if (json == null) return Loc.T("av_err");
        if (json.Value.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
        {
            _known.Remove(Key(server, name));
            Want(server, name);
            Changed?.Invoke();
            return "";
        }
        return Error(json.Value);
    }

    /// <summary>Anmeldung bei Discord vorbereiten; liefert die Adresse für den Browser oder null (Fehlertext in error).</summary>
    public async Task<(string? Url, string Error)> DiscordStartAsync(string server, string name, string token)
    {
        var json = await PostAsync(new { action = "discord_start", server = ServerKey(server), name, owner = Fingerprint(server, token), lang = Loc.Lang });
        if (json == null) return (null, Loc.T("av_err"));
        if (json.Value.TryGetProperty("url", out var u) && u.GetString() is { } url && url.StartsWith("https://discord.com/oauth2/authorize?", StringComparison.Ordinal))
            return (url, "");
        return (null, Error(json.Value));
    }

    public async Task<string> DiscordUnlinkAsync(string server, string name, string token)
    {
        var json = await PostAsync(new { action = "discord_unlink", server = ServerKey(server), name, owner = Fingerprint(server, token) });
        _known.Remove(Key(server, name));
        Want(server, name);
        Changed?.Invoke();
        if (json == null) return Loc.T("av_err");
        return json.Value.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True ? "" : Error(json.Value);
    }

    /// <summary>Nach der Discord-Anmeldung: eigenen Eintrag sofort neu holen.</summary>
    public void Refresh(string server, string name) { _known.Remove(Key(server, name)); _blockedUntil = DateTime.MinValue; Want(server, name); }

    private static string Error(JsonElement j) =>
        (j.TryGetProperty("error", out var e) ? e.GetString() : "") switch
        {
            "owner" => Loc.T("av_err_owner"),
            "discord_off" => Loc.T("av_err_discord_off"),
            "limit" => Loc.T("av_err_limit"),
            _ => Loc.T("av_err")
        };

    private async Task<JsonElement?> PostAsync(object body)
    {
        if (!Enabled) return null;
        var url = _supportUrl + "/api/avatar.php";
        ActivityLog.Net($"HTTPS {new Uri(url).Host} · avatars");
        try
        {
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var resp = await SupportGate.TrackAsync(() => Http.PostAsync(url, content));
            var text = await resp.Content.ReadAsStringAsync();
            if (text.Length > 256 * 1024) return null;
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }
        catch (Exception ex) { Log.Write("avatars: " + ex.Message); return null; }
    }
}
