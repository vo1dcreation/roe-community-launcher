using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

// Portierung der Logik von join-roe-os.cmd (mschnati/roe-os-client) nach C#.
// Dateiformate (roe-join.json, accounts.json, server.pin, backup.json) bleiben kompatibel,
// vorhandene Konten und Server funktionieren also weiter.
namespace ROECommunityLauncher.Roe;

public static class RoePaths
{
    public const int LobbyPort = 8001;
    public const int AccountPort = 8002;
    public const string ClientExe = "Europa_Client.exe";

    private static string AppData => Services.UiTestMode.Active ? Services.UiTestMode.AppDataDir : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static string Root => Path.Combine(AppData, "roe-join");
    public static string SettingsFile => Path.Combine(AppData, "roe-join.json");
    public static string VoiceBackups => Path.Combine(Root, "voice-backup");
    public static string FileCheckCache => Path.Combine(Root, "file-check.json");

    /// <summary>
    /// Ordnername je Server (wie im Skript). Namen nur aus Punkten ("." oder "..") würden aus dem Kontenordner
    /// herausführen und werden deshalb ersetzt.
    /// </summary>
    public static string ServerFolderName(string address) => SafeName(ServerKey(address));

    private static string SafeName(string key)
    {
        var name = Regex.Replace(key, "[^a-z0-9._-]", "_");
        return name == "" || name.All(c => c == '.') ? new string('_', Math.Max(1, name.Length)) : name;
    }

    /// <summary>"host" und "host:8001" sind derselbe Server (8001 ist der Standard-Port der Lobby).</summary>
    public static string ServerKey(string? address)
    {
        var a = (address ?? "").Trim().ToLowerInvariant();
        var m = Regex.Match(a, $@"^(\[[0-9a-f:.]+\]|[^:]+):{LobbyPort}$");
        return m.Success ? m.Groups[1].Value : a;
    }

    /// <summary>
    /// Konten- und Pin-Ordner eines Servers. Wurde der Server früher mit ":8001" eingetragen, liegen die Konten noch im
    /// Ordner "host_8001"; der wird weiter benutzt, solange es den Ordner ohne Port nicht gibt (nichts wird verschoben).
    /// </summary>
    public static string AccountFolder(string server)
    {
        var key = ServerKey(server);
        var folder = Path.Combine(Root, SafeName(key));
        var legacy = Path.Combine(Root, SafeName($"{key}:{LobbyPort}"));
        return !Directory.Exists(folder) && Directory.Exists(legacy) ? legacy : folder;
    }

    /// <summary>Regel-/Backup-Kennung eines Spielordners (12 Hex-Zeichen, wie im Skript).</summary>
    public static string GroupId(string client)
    {
        var h = SHA256.HashData(Encoding.UTF8.GetBytes(client.ToLowerInvariant()));
        return Convert.ToHexString(h)[..12];
    }

    public static bool IsClient(string? folder) =>
        !string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, ClientExe));
}

public static class Hashing
{
    public static string Sha256File(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }
    public static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

public static class Addr
{
    /// <summary>IPv4/IPv6 als Text (IPv4-mapped als IPv4); null bei Loopback, Multicast, Broadcast, Ungültigem.</summary>
    public static string? Canonical(string? word)
    {
        if (string.IsNullOrEmpty(word) || !Regex.IsMatch(word, "^[0-9a-fA-F.:]{2,45}$")) return null;
        if (!word.Contains(':') && !Regex.IsMatch(word, @"^(25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(\.(25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)){3}$")) return null;
        if (!IPAddress.TryParse(word, out var ip)) return null;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var text = ip.ToString();
        if (IPAddress.IsLoopback(ip) || ip.IsIPv6Multicast || text is "0.0.0.0" or "::" or "255.255.255.255") return null;
        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && (ip.GetAddressBytes()[0] & 240) == 224) return null;
        return text;
    }

    public static List<string> Clean(IEnumerable<string?>? list) =>
        (list ?? Enumerable.Empty<string?>()).Select(Canonical).Where(x => x != null).Select(x => x!)
            .Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();

    public static string CleanName(string? text)
    {
        var t = Regex.Replace(text ?? "", @"[\p{C}\p{Zl}\p{Zp}]", "");
        if (t.Length > 40) { t = t[..40]; if (char.IsHighSurrogate(t[39])) t = t[..39]; }
        return t.Trim();
    }
}

public sealed class RoeServer
{
    public string Address { get; set; } = "";
    public long LastUsed { get; set; }
    public string Name { get; set; } = "";
    public List<string> Addresses { get; set; } = new();
    public List<string> Ips { get; set; } = new();
    public string Label => Name != "" ? $"{Name} ({Address})" : Address;
    /// <summary>Für die Liste: mit LRM eingerahmt, damit die Klammer im Arabischen auf der richtigen Seite bleibt.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string ShownLabel => "\u200E" + Label + "\u200E";
}

/// <summary>roe-join.json (gemeinsam mit dem Skript): Spielordner, Firewall/Voice-Wahl, Serverliste.</summary>
public sealed class RoeSettings
{
    public string Client { get; set; } = "";
    public bool? Firewall { get; set; }
    public bool? Voice { get; set; }
    public string VoiceDll { get; set; } = "";
    public List<RoeServer> Servers { get; set; } = new();
    private JsonNode? _steam;

    public static RoeSettings Load()
    {
        var s = new RoeSettings();
        try
        {
            if (!File.Exists(RoePaths.SettingsFile)) return s;
            var root = JsonNode.Parse(File.ReadAllText(RoePaths.SettingsFile)) as JsonObject;
            if (root == null) { SafeIo.KeepBad(RoePaths.SettingsFile); return s; }
            s.Client = root["client"]?.GetValue<string>() ?? "";
            s.Firewall = Bool(root["firewall"]);
            s.Voice = Bool(root["voice"]);
            s.VoiceDll = root["voice_dll"]?.GetValue<string>() ?? "";
            s._steam = root["steam"]?.DeepClone();
            var seen = new HashSet<string>();
            foreach (var n in root["servers"] as JsonArray ?? new JsonArray())
            {
                var addr = (n?["address"]?.ToString() ?? "").Trim();
                if (addr == "" || !seen.Add(RoePaths.ServerFolderName(addr))) continue;
                long last = 0; long.TryParse(n?["last_used"]?.ToString(), out last);
                s.Servers.Add(new RoeServer
                {
                    Address = addr, LastUsed = last, Name = Addr.CleanName(n?["name"]?.ToString()),
                    Addresses = Addr.Clean(StringList(n?["addresses"])), Ips = Addr.Clean(StringList(n?["ips"]))
                });
            }
            s.Servers = s.Servers.OrderByDescending(x => x.LastUsed).ToList();
        }
        catch (Exception ex) { Services.Log.Write("roe-join.json: " + ex.Message); SafeIo.KeepBad(RoePaths.SettingsFile); }
        return s;
    }

    private static bool? Bool(JsonNode? n) => n is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;
    private static IEnumerable<string?> StringList(JsonNode? n) =>
        n is JsonArray a ? a.Select(x => x?.ToString()) : n is JsonValue v ? new[] { v.ToString() } : Enumerable.Empty<string?>();

    public void Save()
    {
        var root = new JsonObject
        {
            ["client"] = Client,
            ["firewall"] = Firewall,
            ["voice"] = Voice,
            ["voice_dll"] = VoiceDll,
            ["servers"] = new JsonArray(Servers.Select(x => (JsonNode)new JsonObject
            {
                ["address"] = x.Address, ["last_used"] = x.LastUsed, ["name"] = x.Name,
                ["addresses"] = new JsonArray(x.Addresses.Select(a => (JsonNode)JsonValue.Create(a)!).ToArray()),
                ["ips"] = new JsonArray(x.Ips.Select(a => (JsonNode)JsonValue.Create(a)!).ToArray())
            }).ToArray())
        };
        if (_steam != null) root["steam"] = _steam.DeepClone();
        ActivityLog.Disk($"write {RoePaths.SettingsFile}");
        Directory.CreateDirectory(Path.GetDirectoryName(RoePaths.SettingsFile)!);
        var tmp = RoePaths.SettingsFile + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        File.Move(tmp, RoePaths.SettingsFile, true);
    }

    // ----- Serverliste -----
    public RoeServer? Find(string address) =>
        Servers.FirstOrDefault(s => RoePaths.ServerFolderName(s.Address) == RoePaths.ServerFolderName(address));

    /// <summary>Server als zuletzt benutzt nach oben (Name/Adressen bleiben).</summary>
    public void AddUse(string address, long now = 0)
    {
        if (now == 0) now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var old = Find(address);
        var entry = new RoeServer { Address = address, LastUsed = now, Name = old?.Name ?? "", Addresses = old?.Addresses ?? new(), Ips = old?.Ips ?? new() };
        var key = RoePaths.ServerFolderName(address);
        Servers = new[] { entry }.Concat(Servers.Where(s => RoePaths.ServerFolderName(s.Address) != key)).ToList();
    }

    public bool SetServerName(string address, string name)
    {
        var s = Find(address);
        if (s == null || s.Name == name) return false;
        s.Name = name; return true;
    }

    public void SetAddresses(string address, List<string>? listed, List<string>? ips)
    {
        var s = Find(address);
        if (s == null) return;
        if (listed != null) s.Addresses = Addr.Clean(listed);
        if (ips != null) s.Ips = Addr.Clean(ips);
    }

    /// <summary>Adressen, die andere gespeicherte Server brauchen.</summary>
    public List<string> KeptAddresses(string address)
    {
        var key = RoePaths.ServerFolderName(address);
        var kept = new List<string?>();
        foreach (var s in Servers.Where(s => RoePaths.ServerFolderName(s.Address) != key))
        {
            kept.AddRange(s.Addresses); kept.AddRange(s.Ips);
            kept.Add(Addr.Canonical(Regex.Replace(s.Address, ":8001$", "")));
        }
        return Addr.Clean(kept);
    }
}

public sealed class RoeAccount
{
    public string Name { get; set; } = "";
    public string Token { get; set; } = "";
    public long LastUsed { get; set; }
}

public static class SafeIo
{
    /// <summary>Unlesbare Datei als "&lt;Name&gt;.bad-yyyyMMddHHmmss" sichern (einmal je Inhalt), damit ein späteres Speichern nicht die einzige Kopie zerstört.</summary>
    public static void KeepBad(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var dir = Path.GetDirectoryName(path)!;
            var name = Path.GetFileName(path);
            var bytes = File.ReadAllBytes(path);
            foreach (var f in Directory.GetFiles(dir, name + ".bad-*"))
                if (new FileInfo(f).Length == bytes.Length && File.ReadAllBytes(f).AsSpan().SequenceEqual(bytes)) return;
            File.Copy(path, Path.Combine(dir, $"{name}.bad-{DateTime.Now:yyyyMMddHHmmss}"), true);
        }
        catch (Exception ex) { Services.Log.Write("Sicherung " + path + ": " + ex.Message); }
    }
}

public static class AccountStore
{
    public static List<RoeAccount> Read(string folder)
    {
        var list = new List<RoeAccount>();
        var path = Path.Combine(folder, "accounts.json");
        try
        {
            if (File.Exists(path))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (doc.RootElement.TryGetProperty("accounts", out var arr) && arr.ValueKind == JsonValueKind.Array)
                    foreach (var a in arr.EnumerateArray())
                    {
                        var token = a.TryGetProperty("token", out var t) ? t.GetString() ?? "" : "";
                        var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                        if (!Regex.IsMatch(token, "^[0-9a-f]{64}$") && (token != "" || name == "")) continue;
                        long last = 0;
                        if (a.TryGetProperty("last_used", out var l) && l.ValueKind == JsonValueKind.Number) l.TryGetInt64(out last);
                        list.Add(new RoeAccount { Name = name == "" ? "?" : name, Token = token, LastUsed = last });
                    }
            }
        }
        catch (Exception ex) { Services.Log.Write("accounts.json: " + ex.Message); SafeIo.KeepBad(path); }
        return list.OrderByDescending(a => a.LastUsed).ToList();
    }

    public static void Save(string folder, List<RoeAccount> accounts)
    {
        Directory.CreateDirectory(folder);
        ActivityLog.Disk($"write {Path.Combine(folder, "accounts.json")} ({accounts.Count} entries)");
        var rows = accounts.Select(a => new { name = a.Name, token = a.Token, last_used = a.LastUsed });
        var file = Path.Combine(folder, "accounts.json");
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(new { accounts = rows }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        File.Move(tmp, file, true);
    }

    public static string? ReadPin(string folder)
    {
        var p = Path.Combine(folder, "server.pin");
        return File.Exists(p) ? File.ReadAllText(p).Trim() : null;
    }
    public static void WritePin(string folder, string pin)
    {
        ActivityLog.Disk($"write {Path.Combine(folder, "server.pin")}");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "server.pin"), pin, Encoding.ASCII);
    }

    public static void SortByUse(List<RoeAccount> list)
    {
        var sorted = list.OrderByDescending(a => a.LastUsed).ToList();
        list.Clear(); list.AddRange(sorted);
    }
}

/// <summary>Antwort auf die Frage zu veränderten Spieldateien.</summary>
public enum RepairChoice { Repair, StartAnyway, Cancel }

/// <summary>Rückfragen an den Spieler (vom UI umgesetzt).</summary>
public interface IPrompt
{
    /// <summary>Kontoname erfragen; null = abgebrochen. <paramref name="problem"/>: z. B. "Name vergeben".</summary>
    Task<string?> AskNameAsync(string? problem);
    Task<bool> ConfirmAsync(string title, string text, string yes, string no);
    /// <summary>Drei Knöpfe: reparieren, trotzdem starten, abbrechen. Escape/Schließen = abbrechen.</summary>
    Task<RepairChoice> AskRepairAsync(string title, string text, string repair, string startAnyway);
}
