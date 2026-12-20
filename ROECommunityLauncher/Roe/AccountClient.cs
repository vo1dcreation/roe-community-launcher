using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher.Roe;

/// <summary>Account-Dienst des Servers (TLS, Port 8002, Zeilenprotokoll) und Server-Kontakt.</summary>
public static class AccountClient
{
    /// <summary>Version des Join-Protokolls, die dieser Launcher dem Server gegenüber anbietet (wie join-roe-os.cmd 1.0).</summary>
    public const string JoinVersion = "1.1";
    public const string DefaultUrl = "https://github.com/mschnati/roe-os-client";

    /// <summary>Eine Anfrage; null, wenn der Dienst nicht antwortet (Server ohne Account-Dienst).</summary>
    /// <remarks>
    /// Antwortet der Dienst nach dem Verbindungsaufbau nicht rechtzeitig (z. B. in gefilterten Netzen), gibt es eine
    /// <see cref="TimeoutException"/> mit verständlicher Meldung. Eine <see cref="OperationCanceledException"/> bedeutet nur noch
    /// „vom Aufrufer abgebrochen“.
    /// </remarks>
    public static async Task<string?> InvokeAsync(string ip, string folder, string line, CancellationToken ct = default, int maxBytes = 64 * 1024)
    {
        // UI-Testmodus: nie ein Socket, die Antwort steht in einer Datei (fehlt sie: null wie bei einem Server ohne Antwort)
        if (UiTestMode.Active) return UiTestMode.AccountReply(line, maxBytes);
        try { return await InvokeCoreAsync(ip, folder, line, ct, maxBytes); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Services.Log.Write($"account service {ip}:{RoePaths.AccountPort}: timeout ({line.Split(' ')[0]})");
            throw new TimeoutException(Loc.T("err_timeout", $"{ip}:{RoePaths.AccountPort}"));
        }
    }

    private static async Task<string?> InvokeCoreAsync(string ip, string folder, string line, CancellationToken ct, int maxBytes)
    {
        // protokolliert wird nur der Befehlsname, nie Schlüssel oder Namen
        ActivityLog.Net($"{ip}:{RoePaths.AccountPort} · TLS · command {line.Split(' ')[0]}");
        using var tcp = new TcpClient();
        try
        {
            using var connect = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connect.CancelAfter(5000);
            await tcp.ConnectAsync(ip, RoePaths.AccountPort, connect.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (SocketException) { return null; }

        string pin = "";
        var options = new SslClientAuthenticationOptions
        {
            // Servername im Handshake wie im Skript von Barrufet (27.11.2026): "roe-os.de" statt "roe_server",
            // weil Internetfilter (z. B. im Iran) Handshakes mit dem alten Namen verwerfen. Vertrauen entsteht weiterhin nur über den Pin.
            TargetHost = "roe-os.de",
            EnabledSslProtocols = SslProtocols.Tls12,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            RemoteCertificateValidationCallback = (_, cert, _, _) =>
            {
                if (cert != null) pin = Convert.ToHexString(SHA256.HashData(cert.GetRawCertData())).ToLowerInvariant();
                return true; // Vertrauen entsteht durch das Pinning unten
            }
        };

        using var io = CancellationTokenSource.CreateLinkedTokenSource(ct);
        io.CancelAfter(5000);
        await using var ssl = new SslStream(tcp.GetStream(), false);
        await ssl.AuthenticateAsClientAsync(options, io.Token);

        // Ohne Zertifikat gibt es nichts anzupinnen: abbrechen, statt einen leeren Pin zu speichern.
        if (pin.Length != 64) throw new InvalidOperationException(Loc.T("err_nocert"));
        var known = AccountStore.ReadPin(folder);
        if (known != null)
        {
            if (!known.Equals(pin, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(Loc.T("err_pin", Path.Combine(folder, "server.pin")));
        }
        else AccountStore.WritePin(folder, pin);

        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        await ssl.WriteAsync(bytes, io.Token);
        await ssl.FlushAsync(io.Token);
        return await ReadLineLimitedAsync(ssl, io.Token, maxBytes);
    }

    /// <summary>Eine Antwortzeile lesen, höchstens maxBytes (Standard 64 KB; schützt vor endlosen Antworten eines fremden Servers).</summary>
    private static async Task<string?> ReadLineLimitedAsync(Stream stream, CancellationToken ct, int maxBytes)
    {
        int Max = Math.Clamp(maxBytes, 1024, 1024 * 1024);
        var buffer = new MemoryStream();
        var one = new byte[1024];
        while (buffer.Length < Max)
        {
            int n = await stream.ReadAsync(one.AsMemory(0, (int)Math.Min(one.Length, Max - buffer.Length)), ct);
            if (n == 0) break;
            int nl = Array.IndexOf(one, (byte)'\n', 0, n);
            if (nl >= 0) { buffer.Write(one, 0, nl); return Encoding.UTF8.GetString(buffer.ToArray()).TrimEnd('\r'); }
            buffer.Write(one, 0, n);
        }
        if (buffer.Length == 0) return null;
        if (buffer.Length >= Max) throw new InvalidDataException("reply too long");
        return Encoding.UTF8.GetString(buffer.ToArray()).TrimEnd('\r');
    }

    // ---------- Antworten auswerten ----------
    private static readonly Dictionary<string, (DateTime At, string? Reply)> StatsCache = new();

    public static async Task<string?> StatsAsync(string ip, string folder)
    {
        var now = DateTime.UtcNow;
        lock (StatsCache) if (StatsCache.TryGetValue(ip, out var last) && (now - last.At).TotalSeconds < 10) return last.Reply;
        var reply = await InvokeAsync(ip, folder, "STATS");
        lock (StatsCache) StatsCache[ip] = (now, reply);
        return reply;
    }

    public sealed class RegionStat
    {
        public int Zone; public string Label = ""; public string Name = "";
        public int Online, Searching, Matches; public bool Down; public string Modes = "";
        /// <summary>Suchende je Modus in Spielreihenfolge, z. B. ("Solo FPP", 2).</summary>
        public List<(string Mode, int Count)> ModeList = new();
        public string Title => $"{Name} ({Label.ToUpperInvariant()})";
        public string Detail => Down ? Loc.T("stat_offline") : Loc.T("info_line", Online, Matches, Searching) + (Modes != "" ? $" ({Modes})" : "");
    }

    /// <summary>Suchende pro Modus ("solo-tpp:2;squad-fpp:1", "-" = keine) in Spielreihenfolge; Unbekanntes bleibt weg.</summary>
    /// <summary>Bezeichnung eines Modus wie "solo-fpp" → "Solo FPP" (lokalisiert); unbekannte Modi bereinigt.</summary>
    public static string ModeLabel(string mode)
    {
        var m = Regex.Match(mode ?? "", @"^(solo|duo|squad|training)-(tpp|fpp)$");
        if (m.Success) return Loc.T("mode_" + m.Groups[1].Value) + (m.Groups[2].Value == "fpp" ? " FPP" : "");
        var t = Regex.Replace(mode ?? "", @"[^A-Za-z0-9 ._-]", "");
        return t.Length > 24 ? t[..24] : t;
    }

    /// <summary>Suchende je Modus als Liste (Feld "solo-tpp:2;squad-fpp:1"); Reihenfolge wie im Spiel.</summary>
    public static List<(string Mode, int Count)> ModeCounts(string field)
    {
        var counts = new Dictionary<string, int>();
        foreach (var part in (field ?? "").Split(';'))
        {
            var m = Regex.Match(part, @"^(solo|duo|squad|training)-(tpp|fpp):(\d{1,9})$");
            if (m.Success && int.Parse(m.Groups[3].Value) != 0) counts[$"{m.Groups[1].Value}-{m.Groups[2].Value}"] = int.Parse(m.Groups[3].Value);
        }
        var list = new List<(string, int)>();
        foreach (var mode in new[] { "solo", "duo", "squad", "training" })
            foreach (var view in new[] { "tpp", "fpp" })
                if (counts.TryGetValue($"{mode}-{view}", out var n)) list.Add((ModeLabel($"{mode}-{view}"), n));
        return list;
    }

    /// <summary>Warteschlangen aus INFO ("queue.solo-tpp=2,30"): Modus, Suchende, maximale Wartezeit in Sekunden.</summary>
    public static List<(string Mode, int Count, int Seconds)> InfoQueues(string? reply)
    {
        var list = new List<(string, int, int)>();
        if (reply == null || !reply.StartsWith("OK ", StringComparison.Ordinal)) return list;
        foreach (var pair in reply[3..].Split(' '))
        {
            var q = Regex.Match(pair, @"^queue\.([A-Za-z0-9._-]{1,32})=(\d{1,9}),(\d{1,9})$");
            if (q.Success) list.Add((ModeLabel(q.Groups[1].Value), int.Parse(q.Groups[2].Value), int.Parse(q.Groups[3].Value)));
            if (list.Count >= 16) break;
        }
        return list;
    }

    public static string QueueCounts(string field)
    {
        var counts = new Dictionary<string, int>();
        foreach (var part in field.Split(';'))
        {
            var m = Regex.Match(part, @"^(solo|duo|squad|training)-(tpp|fpp):(\d{1,9})$");
            if (m.Success && int.Parse(m.Groups[3].Value) != 0) counts[$"{m.Groups[1].Value}-{m.Groups[2].Value}"] = int.Parse(m.Groups[3].Value);
        }
        var shown = new List<string>();
        foreach (var mode in new[] { "solo", "duo", "squad", "training" })
            foreach (var view in new[] { "tpp", "fpp" })
                if (counts.TryGetValue($"{mode}-{view}", out var n))
                    shown.Add($"{Loc.T("mode_" + mode)}{(view == "fpp" ? " FPP" : "")} {n}");
        return string.Join(", ", shown);
    }

    /// <summary>STATS: eine Region je Wort "zone,label,online,suchend,matches,name[,state[,modi]]". Älterer Server: ohne Modi.</summary>
    public static List<RegionStat> ParseStats(string? reply)
    {
        var list = new List<RegionStat>();
        if (reply == null || (reply != "OK" && !reply.StartsWith("OK ", StringComparison.Ordinal))) return list;
        foreach (var word in reply.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1))
        {
            var f = word.Split(',');
            if (f.Length < 6 || !Regex.IsMatch(f[0], @"^\d+$") || !Regex.IsMatch(f[1], "^[a-z]{1,12}$") ||
                f.Skip(2).Take(3).Any(x => !Regex.IsMatch(x, @"^\d{1,9}$"))) continue;
            string name = "";
            try { name = Uri.UnescapeDataString(f[5]); } catch { }
            name = new string(name.Where(c => !char.IsControl(c)).ToArray());
            if (name.Length > 40) name = name[..40];
            name = Regex.Replace(name, @"\s+SERVER$", "").Trim();
            if (name == "") name = $"Zone {f[0]}";
            list.Add(new RegionStat
            {
                Zone = int.Parse(f[0]), Label = f[1], Name = name,
                Online = int.Parse(f[2]), Searching = int.Parse(f[3]), Matches = int.Parse(f[4]),
                Down = f.Length > 6 && f[6] == "down",
                Modes = f.Length > 7 ? QueueCounts(f[7]) : "",
                ModeList = f.Length > 7 ? ModeCounts(f[7]) : new()
            });
        }
        return list;
    }

    public static List<string> FormatStats(string? reply) => ParseStats(reply).Select(r => $"{r.Title}: {r.Detail}").ToList();

    public static string FormatInfo(string? reply)
    {
        if (reply == null || reply.Length < 3) return "";
        var values = new Dictionary<string, int>();
        foreach (var pair in reply[3..].Split(' '))
        {
            var m = Regex.Match(pair, @"^([a-z_]+)=(\d{1,9})$");
            if (m.Success) values[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
        }
        int G(string k) => values.TryGetValue(k, out var v) ? v : 0;
        var text = Loc.T("info_line", G("players"), G("matches"), G("waiting"));
        if (G("restarting") > 0) text += " · " + Loc.T("info_restart");
        return text;
    }

    /// <summary>Zahlen aus INFO (players, matches, waiting, restarting …).</summary>
    public static Dictionary<string, int> InfoValues(string? reply)
    {
        var values = new Dictionary<string, int>();
        if (reply == null || !reply.StartsWith("OK ", StringComparison.Ordinal)) return values;
        foreach (var pair in reply[3..].Split(' '))
        {
            var m = Regex.Match(pair, @"^([a-z_]+)=(\d{1,9})$");
            if (m.Success) values[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
        }
        return values;
    }

    public static bool Restarting(string? info) => info != null && Regex.IsMatch(info, "(^| )restarting=[1-9]");

    public static string FormatNow(string? info, string? stats)
    {
        var regions = FormatStats(stats);
        var text = regions.Count == 0 ? FormatInfo(info) : string.Join(" | ", regions);
        if (regions.Count > 0 && Restarting(info)) text += " · " + Loc.T("info_restart");
        return text;
    }

    public static string InfoServerName(string? reply)
    {
        var m = Regex.Match(reply ?? "", @"(^| )name=(\S*)$");
        if (!m.Success) return "";
        try { return Addr.CleanName(Uri.UnescapeDataString(m.Groups[2].Value)); } catch { return ""; }
    }

    private static int[]? VersionKey(string v)
    {
        if (!Regex.IsMatch(v, @"^\d{1,6}(\.\d{1,6}){0,3}$")) return null;
        var parts = v.Split('.').Select(int.Parse).Concat(new[] { 0, 0, 0 }).Take(4).ToArray();
        return parts;
    }
    public static int CompareVersion(string a, string b)
    {
        var x = VersionKey(a) ?? new[] { 0, 0, 0, 0 }; var y = VersionKey(b) ?? new[] { 0, 0, 0, 0 };
        for (int i = 0; i < 4; i++) if (x[i] != y[i]) return x[i] < y[i] ? -1 : 1;
        return 0;
    }

    /// <summary>Wirft, wenn der Server eine neuere Version verlangt; sonst ggf. ein Hinweistext.</summary>
    public static string? VersionNotice(string? reply)
    {
        if (reply == null || !reply.StartsWith("OK ", StringComparison.Ordinal)) return null;
        var values = new Dictionary<string, string>();
        foreach (var pair in reply[3..].Split(' '))
        {
            var m = Regex.Match(pair, "^([a-z_]+)=(.*)$");
            if (m.Success) values[m.Groups[1].Value] = m.Groups[2].Value;
        }
        string Get(string k) => values.TryGetValue(k, out var v) && VersionKey(v) != null ? v : "0";
        var min = Get("min"); var cur = Get("current");
        var url = DefaultUrl;
        try
        {
            var u = Regex.Replace(Uri.UnescapeDataString(values.GetValueOrDefault("url", "")), @"[\p{C}\s]", "");
            if (u.Length > 200) u = u[..200];
            if (Regex.IsMatch(u, "^https?://.")) url = u;
        }
        catch { }
        if (CompareVersion(JoinVersion, min) < 0)
            throw new InvalidOperationException(Loc.T("err_old", JoinVersion, min, url));
        if (CompareVersion(JoinVersion, cur) < 0) return Loc.T("notice_new", cur, url);
        return null;
    }

    /// <summary>ADDRESSES: weitere Adressen, die das Spiel für diesen Server braucht; null ohne "OK".</summary>
    public static List<string>? ServerAddresses(string? reply)
    {
        if (reply == null || (reply != "OK" && !reply.StartsWith("OK ", StringComparison.Ordinal))) return null;
        var found = new List<string>();
        foreach (var word in reply[2..].Split(' '))
        {
            var a = Addr.Canonical(word);
            if (a != null && !found.Contains(a) && found.Count < 64) found.Add(a);
        }
        return found;
    }

    /// <summary>admin, gm, editor (nur Custom-Room-Editor), player; unbekannt = "" (laut API: nicht als Spieler behandeln).</summary>
    public static string Role(string? reply) => reply switch { "OK admin" => "admin", "OK gm" => "gm", "OK editor" => "editor", "OK public" => "public", "OK player" => "player", _ => "" };

    /// <summary>
    /// Chat im Spiel nur, wenn der Server es für dieses Konto erlaubt (GMCHAT, seit 13.12.2026 wie in Barrufets
    /// join-roe-os): „OK on“ nur für GM, Moderator, Admin und den Betreiber. Alles andere (OK off, INVALID eines
    /// älteren Servers, keine Antwort) heißt nein.
    /// </summary>
    public static async Task<bool> GameChatAsync(string ip, string folder, string token)
    {
        if (token == "") return false;
        try { return await InvokeAsync(ip, folder, $"GMCHAT {token}") == "OK on"; }
        catch { return false; }
    }

    // ---------- Server-Kontakt ----------
    public sealed class Contact
    {
        public string? Info; public string Name = ""; public string TooOld = ""; public string? Notice;
        public List<string>? Listed; public List<RegionStat> Regions = new();
    }

    public static async Task<Contact> ConnectAsync(string ip, string folder, IReadOnlyCollection<string> serverIps, bool addresses)
    {
        var r = new Contact { Info = await InvokeAsync(ip, folder, "INFO") };
        if (string.IsNullOrEmpty(r.Info)) return r;
        if (r.Info.StartsWith("OK ", StringComparison.Ordinal)) r.Name = InfoServerName(r.Info);
        string? versionReply = null;
        try { versionReply = await InvokeAsync(ip, folder, "VERSION"); } catch (InvalidOperationException) { throw; } catch { }
        try { r.Notice = VersionNotice(versionReply); } catch (InvalidOperationException ex) { r.TooOld = ex.Message; return r; }
        if (addresses)
        {
            try
            {
                var listed = ServerAddresses(await InvokeAsync(ip, folder, "ADDRESSES"));
                if (listed != null) r.Listed = listed.Where(a => !serverIps.Contains(a)).ToList();
            }
            catch (InvalidOperationException) { throw; }
            catch { }
        }
        try { r.Regions = ParseStats(await StatsAsync(ip, folder)); } catch (InvalidOperationException) { throw; } catch { }
        return r;
    }

    // ---------- Konten ----------
    private static async Task<string> StopRefused(string reply, string? name, string ip, string folder, string token = "")
    {
        if (reply == "LIMIT") throw new InvalidOperationException(Loc.T("err_limit"));
        if (reply == "BANNED")
        {
            var text = string.IsNullOrEmpty(name) ? Loc.T("err_banned_addr") : Loc.T("err_banned", name);
            throw new InvalidOperationException(text + await BanDetailsAsync(ip, folder, token));
        }
        throw new InvalidOperationException(Loc.T("err_reply", SafeName(reply)));
    }

    /// <summary>
    /// Nach BANNED: bis wann und warum (BAN, seit 05.12.2026). „OK &lt;bis&gt; &lt;Grund&gt;“, bis = Unix-Sekunden, 0 = dauerhaft,
    /// Grund prozentkodiert oder „-“. Ältere Server kennen BAN nicht: dann bleibt es beim allgemeinen Text.
    /// </summary>
    private static async Task<string> BanDetailsAsync(string ip, string folder, string token)
    {
        try
        {
            var reply = await InvokeAsync(ip, folder, token != "" ? $"BAN {token}" : "BAN") ?? "";
            var m = Regex.Match(reply, @"^OK (\d{1,12}) (\S+)");
            if (!m.Success) return "";
            var until = long.Parse(m.Groups[1].Value);
            var reason = m.Groups[2].Value == "-" ? "" : Uri.UnescapeDataString(m.Groups[2].Value);
            reason = new string(reason.Where(c => !char.IsControl(c)).Take(200).ToArray()).Trim();
            var when = until == 0 ? Loc.T("err_ban_forever")
                : Loc.T("err_ban_until", DateTimeOffset.FromUnixTimeSeconds(until).ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture));
            return "\n\n" + when + (reason != "" ? "\n" + Loc.T("err_ban_reason", reason) : "");
        }
        catch { return ""; }
    }

    /// <summary>Neues Konto; null, wenn der Server keinen Account-Dienst hat.</summary>
    public static async Task<RoeAccount?> NewAccountAsync(string ip, string folder, List<RoeAccount> accounts, string? name, IPrompt prompt)
    {
        if (string.IsNullOrEmpty(name))
        {
            var reply = await InvokeAsync(ip, folder, "NEW");
            if (reply == null) return null;
            var m = Regex.Match(reply, "^OK ([0-9a-f]{64}) (.+)$");
            if (m.Success)
            {
                var e = new RoeAccount { Name = SafeName(m.Groups[2].Value), Token = m.Groups[1].Value, LastUsed = Now() };
                accounts.Insert(0, e); AccountStore.Save(folder, accounts);
                return e;
            }
            if (reply != "NAME-REQUIRED") await StopRefused(reply, null, ip, folder);
            name = await prompt.AskNameAsync(null) ?? throw new OperationCanceledException();
        }
        while (true)
        {
            var reply = await InvokeAsync(ip, folder, $"CLAIM {name}");
            if (reply == null) return null;
            var m = Regex.Match(reply, "^OK ([0-9a-f]{64})$");
            if (m.Success)
            {
                var e = new RoeAccount { Name = name, Token = m.Groups[1].Value, LastUsed = Now() };
                accounts.Insert(0, e); AccountStore.Save(folder, accounts);
                return e;
            }
            if (reply != "TAKEN" && reply != "INVALID") await StopRefused(reply, name, ip, folder);
            name = await prompt.AskNameAsync(Loc.T("ask_name_taken", name)) ?? throw new OperationCanceledException();
        }
    }

    /// <summary>Texte vom Server ohne Steuerzeichen und begrenzt, bevor sie angezeigt oder gespeichert werden.</summary>
    public static string SafeName(string? text)
    {
        var t = new string((text ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        return t.Length > 64 ? t[..64] : t;
    }

    public static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public sealed class Login { public string? Uid; public string Name = ""; }

    private static Login SavePlainName(string folder, List<RoeAccount> accounts, string name)
    {
        var e = accounts.FirstOrDefault(a => a.Token == "" && a.Name == name);
        if (e == null) { e = new RoeAccount { Name = name }; accounts.Insert(0, e); }
        e.LastUsed = Now();
        AccountStore.SortByUse(accounts);
        AccountStore.Save(folder, accounts);
        return new Login { Uid = null, Name = name };
    }

    /// <summary>Gibt es für den Server einen gespeicherten Pin, hatte er schon einen Account-Dienst: dann ist „keine Antwort“ ein Fehler.</summary>
    private static void RequireService(string ip, string folder)
    {
        if (AccountStore.ReadPin(folder) != null)
            throw new InvalidOperationException(Loc.T("err_noservice", ip, RoePaths.AccountPort));
    }

    public static async Task<Login> LoginAsync(string ip, string folder, List<RoeAccount> accounts, RoeAccount? entry, IPrompt prompt)
    {
        if (entry != null && entry.Token == "")
        {
            var named = entry;
            entry = await NewAccountAsync(ip, folder, accounts, named.Name, prompt);
            if (entry != null) { accounts.Remove(named); AccountStore.Save(folder, accounts); }
            else { RequireService(ip, folder); return SavePlainName(folder, accounts, named.Name); }
        }
        if (entry == null)
        {
            entry = await NewAccountAsync(ip, folder, accounts, null, prompt);
            if (entry == null)
            {
                RequireService(ip, folder);
                var n = await prompt.AskNameAsync(null) ?? throw new OperationCanceledException();
                return SavePlainName(folder, accounts, n);
            }
        }
        bool reclaimed = false;
        while (true)
        {
            var reply = await InvokeAsync(ip, folder, $"LOGIN2 {entry.Token}");
            // Konto mit Schlüssel: keine Antwort ist ein Fehler, sonst startet das Spiel stillschweigend ohne das Konto (-uid=1)
            if (reply == null) throw new InvalidOperationException(Loc.T("err_noservice", ip, RoePaths.AccountPort));
            if (reply == "DENIED" && !reclaimed)
            {
                var claim = Regex.Match(await InvokeAsync(ip, folder, $"CLAIM {entry.Name}") ?? "", "^OK ([0-9a-f]{64})$");
                if (!claim.Success)
                    throw new InvalidOperationException(Loc.T("err_denied", entry.Name));
                entry.Token = claim.Groups[1].Value;
                AccountStore.Save(folder, accounts);
                reclaimed = true; continue;
            }
            var m = Regex.Match(reply, "^OK ([0-9]+) (.+)$");
            if (m.Success)
            {
                entry.Name = SafeName(m.Groups[2].Value); entry.LastUsed = Now();
                AccountStore.SortByUse(accounts); AccountStore.Save(folder, accounts);
                return new Login { Uid = m.Groups[1].Value, Name = entry.Name };
            }
            await StopRefused(reply, entry.Name, ip, folder, entry.Token);
        }
    }

    /// <summary>Server ohne Account-Dienst: Name auf dem Lobby-Port anmelden.</summary>
    public static async Task<string> RegisterLobbyNameAsync(string ip, string name)
    {
        if (UiTestMode.Active) { UiTestMode.Log("LOBBY MISS ROE-NAME (no socket in UI test mode)"); throw new InvalidOperationException(Loc.T("err_nolobby", ip, RoePaths.LobbyPort)); }
        ActivityLog.Net($"{ip}:{RoePaths.LobbyPort} · register player name (ROE-NAME)");
        using var tcp = new TcpClient();
        using var cts = new CancellationTokenSource(5000);
        try { await tcp.ConnectAsync(ip, RoePaths.LobbyPort, cts.Token); }
        catch { throw new InvalidOperationException(Loc.T("err_nolobby", ip, RoePaths.LobbyPort)); }
        var stream = tcp.GetStream();
        await stream.WriteAsync(Encoding.UTF8.GetBytes($"ROE-NAME {name}\n"), cts.Token);
        var buf = new byte[128]; var reply = "";
        try { reply = Encoding.UTF8.GetString(buf, 0, await stream.ReadAsync(buf, cts.Token)).Trim(); } catch { }
        return reply;
    }

    /// <summary>Für ein Konto mit Schlüssel: Rolle (admin/gm/editor/player) oder "".</summary>
    public static async Task<string> RoleOfAsync(string ip, string folder, RoeAccount a) =>
        a.Token == "" ? "" : Role(await InvokeAsync(ip, folder, $"ROLE {a.Token}"));

    /// <summary>Einmal-Login-Link der Admin-Seite oder Problemtext.</summary>
    public static async Task<(string Url, string Problem)> AdminLinkAsync(string ip, string folder, string host, RoeAccount a)
    {
        if (a.Token == "") return ("", Loc.T("adm_choose"));
        if (Role(await InvokeAsync(ip, folder, $"ROLE {a.Token}")) == "player") return ("", Loc.T("adm_nogm"));
        var reply = await InvokeAsync(ip, folder, $"WEB {a.Token}");
        switch (reply)
        {
            case "DENIED": return ("", Loc.T("adm_nogm"));
            case null: case "": case "NONE": case "INVALID": return ("", Loc.T("adm_none"));
            case "LIMIT": return ("", Loc.T("adm_limit"));
            case "BANNED": return ("", Loc.T("err_banned", a.Name));
        }
        var m = Regex.Match(reply, @"^OK ([0-9a-f]{64}) (\S+)");
        if (!m.Success) return ("", Loc.T("err_reply", SafeName(reply)));
        var ticket = m.Groups[1].Value; var b = m.Groups[2].Value;
        if (b == "-")
        {
            bool domain = !IPAddress.TryParse(host, out _) && Regex.IsMatch(host, @"^[A-Za-z0-9-]{1,63}(\.[A-Za-z0-9-]{1,63})+$");
            if (!domain) return ("", Loc.T("adm_none"));
            b = $"https://admin.{host.ToLowerInvariant()}";
        }
        else
        {
            try { b = Uri.UnescapeDataString(b); } catch { b = ""; }
            if (!Regex.IsMatch(b, @"^https?://[!-~]+$") || b.Length > 200) return ("", Loc.T("adm_none"));
            b = b.TrimEnd('/');
        }
        // Die Admin-Seite kennt en, da, de, fr, es, ru, pt; sonst Englisch
        var lang = Loc.Lang is "de" or "ru" ? Loc.Lang : "en";
        return ($"{b}/login?ticket={ticket}&lang={lang}", "");
    }

    public static async Task UpdateNamesAsync(string ip, string folder, List<RoeAccount> accounts)
    {
        bool changed = false;
        foreach (var a in accounts.Where(x => x.Token != ""))
        {
            var reply = await InvokeAsync(ip, folder, $"NAME {a.Token}");
            if (reply == null || (!reply.StartsWith("OK ") && reply != "DENIED")) break;
            if (reply.StartsWith("OK ") && reply.Length > 3 && SafeName(reply[3..]) != a.Name) { a.Name = SafeName(reply[3..]); changed = true; }
        }
        if (changed) AccountStore.Save(folder, accounts);
    }
}
