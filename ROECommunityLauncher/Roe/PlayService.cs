using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

using ROECommunityLauncher.Services;

namespace ROECommunityLauncher.Roe;

public sealed class PlayOptions
{
    public string Client = "";
    public string Server = "";
    public RoeAccount? Account;
    public bool NewAccount;
    public bool UseVoice;
    public bool SkipFileCheck;
    public int SteamAppId;
}

/// <summary>Der komplette Beitritt: Dateien prüfen, Server kontaktieren, Firewall, Login, Spiel starten.</summary>
public sealed class PlayService
{
    private readonly IPrompt _prompt;
    private readonly Action<string> _log;
    private readonly Action<string> _stats;
    private readonly Action<List<AccountClient.RegionStat>> _regions;
    private readonly Action<bool> _gameState;
    private readonly Action<bool>? _connectionProblem;

    public PlayService(IPrompt prompt, Action<string> log, Action<string> stats, Action<List<AccountClient.RegionStat>> regions, Action<bool> gameState,
        Action<bool>? connectionProblem = null)
    { _prompt = prompt; _log = log; _stats = stats; _regions = regions; _gameState = gameState; _connectionProblem = connectionProblem; }

    /// <summary>Regionstabelle aktualisieren; ohne Regionen (älterer Server) die INFO-Zeile.</summary>
    private void ShowStats(string? info, string? stats)
    {
        var regions = AccountClient.ParseStats(stats);
        if (regions.Count > 0) _regions(regions);
        else if (info != null && info.StartsWith("OK ")) _stats(AccountClient.FormatInfo(info));
    }

    public static string ServerHost(string server)
    {
        var m = Regex.Match(server, @"^(.+):(\d{1,5})$");
        if (m.Success)
        {
            if (int.Parse(m.Groups[2].Value) != RoePaths.LobbyPort)
                throw new InvalidOperationException(Loc.T("pf_port", RoePaths.LobbyPort, m.Groups[2].Value));
            return m.Groups[1].Value;
        }
        return server;
    }

    private static readonly Dictionary<string, DateTime> DnsFailed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Beim Hinzufügen eines Servers: Merker für fehlgeschlagene Auflösung vergessen, damit sofort neu geprüft wird.</summary>
    public static void ForgetDnsFailure(string host) { lock (DnsFailed) DnsFailed.Remove(host); }

    public static async Task<List<string>> ResolveIpsAsync(string host)
    {
        // UI-Testmodus: keine DNS-Abfrage; die IP wird nie verbunden (Account-Dienst und HTTP antworten aus Dateien)
        if (UiTestMode.Active) { UiTestMode.Log($"DNS skipped {host} -> 127.0.0.1"); return new List<string> { "127.0.0.1" }; }
        if (IPAddress.TryParse(host, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) return new List<string> { ip.ToString() };
        // Nicht auflösbare Namen nicht bei jedem Takt erneut nachschlagen (5 min Pause)
        lock (DnsFailed)
            if (DnsFailed.TryGetValue(host, out var failedAt) && DateTime.UtcNow - failedAt < TimeSpan.FromMinutes(5))
                throw new InvalidOperationException(Loc.T("pf_nohost", host));
        ActivityLog.Net($"DNS lookup {host}");
        IPAddress[] found;
        try { found = await Dns.GetHostAddressesAsync(host); }
        catch (System.Net.Sockets.SocketException ex) when (ex.SocketErrorCode is System.Net.Sockets.SocketError.HostNotFound or System.Net.Sockets.SocketError.NoData)
        {
            lock (DnsFailed) DnsFailed[host] = DateTime.UtcNow;
            throw new InvalidOperationException(Loc.T("pf_nohost", host));
        }
        lock (DnsFailed) DnsFailed.Remove(host);
        var ips = found.Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).Select(a => a.ToString()).ToList();
        if (ips.Count == 0) throw new InvalidOperationException(Loc.T("pf_noipv4", host));
        return ips;
    }

    public async Task<string> RunAsync(PlayOptions o)
    {
        var client = await Task.Run(() => GameFiles.ValidateClient(o.Client));

        if (!o.SkipFileCheck)
        {
            _log(Loc.T("pf_files"));
            var found = await Task.Run(() => GameFiles.ChangedFiles(client));
            if (found.Count > 0) await AskChangedFilesAsync(found, client, o.SteamAppId);
        }

        var hostName = ServerHost(o.Server);
        ForgetDnsFailure(hostName);   // ausdrücklicher Beitritt: immer neu auflösen, nicht den 5-min-Merker abwarten
        var settings = RoeSettings.Load();
        settings.Client = client;
        settings.Voice = o.UseVoice;
        settings.AddUse(o.Server);
        settings.Save();

        var serverIps = await ResolveIpsAsync(hostName);
        var serverIp = serverIps[0];
        _log(Loc.T("pf_contact", serverIp));
        var folder = RoePaths.AccountFolder(o.Server);
        var contact = await AccountClient.ConnectAsync(serverIp, folder, serverIps, true);
        // Nach jedem Warten vor dem Ändern neu laden, damit gleichzeitige Änderungen nicht überschrieben werden
        settings = RoeSettings.Load();
        if (contact.Info != null && contact.Info.StartsWith("OK ") && settings.SetServerName(o.Server, contact.Name)) settings.Save();
        if (contact.TooOld != "") throw new InvalidOperationException(contact.TooOld);
        if (contact.Notice != null) _log(contact.Notice);
        if (contact.Regions.Count > 0) _regions(contact.Regions);

        var rememberAddresses = await UpdateFirewallAsync(client, settings, o.Server, serverIps, contact.Listed, settings.Firewall == true);
        settings = RoeSettings.Load();
        if (rememberAddresses) settings.SetAddresses(o.Server, contact.Listed, serverIps.Where(i => !i.StartsWith("127.")).ToList());
        settings.Save();

        var accounts = AccountStore.Read(folder);
        RoeAccount? entry = null;
        if (!o.NewAccount)
        {
            entry = o.Account == null ? null : accounts.FirstOrDefault(a => o.Account.Token != "" ? a.Token == o.Account.Token : a.Token == "" && a.Name == o.Account.Name);
            if (entry == null) throw new InvalidOperationException(Loc.T("pf_account_missing"));
        }
        var login = await AccountClient.LoginAsync(serverIp, folder, accounts, entry, _prompt);
        bool service = login.Uid != null;
        if (!service)
        {
            var reply = await AccountClient.RegisterLobbyNameAsync(serverIp, login.Name);
            if (reply == "OK") _log(Loc.T("pf_name_ok", login.Name));
            else if (reply != "") _log(Loc.T("pf_name_rejected", AccountClient.SafeName(reply)));
            else _log(Loc.T("pf_name_none"));
        }
        var uid = login.Uid ?? "1";
        _log(Loc.T("pf_logged", login.Name));

        if (service)
        {
            string? info = null, stats = null;
            try { info = await AccountClient.InvokeAsync(serverIp, folder, "INFO"); } catch { }
            try { stats = await AccountClient.StatsAsync(serverIp, folder); } catch { }
            ShowStats(info, stats);
        }

        // ----- Spiel starten -----
        _log(Loc.T("pf_starting"));
        ActivityLog.Sys($"start {Path.Combine(client, RoePaths.ClientExe)} -language=en -garena -uid=<account-id> -server={serverIp}:{RoePaths.LobbyPort}");
        bool voiceOn = false;
        if (o.UseVoice) voiceOn = await Task.Run(() => VoiceService.Install(client, VoiceService.BundledDll, _log));
        // Chat im Spiel mit Enter: nur, wenn der Server es für dieses Konto erlaubt (GMCHAT)
        // Bei einem reinen Namens-Konto legt LoginAsync ein neues an; entry hat dann noch den leeren Schlüssel
        var chatToken = (entry is { Token: not "" } ? entry : accounts.FirstOrDefault(a => a.Name == login.Name))?.Token ?? "";
        var chatAllowed = service && await AccountClient.GameChatAsync(serverIp, folder, chatToken);
        bool chatMarker = chatAllowed && await Task.Run(() => ChatMarker.Add(client, _log));
        // Ohne Freigabe darf die Datei nicht liegen, auch keine fremde oder von Hand angelegte: Sie schaltet im Client von
        // 2022 mehr frei als den Chat (u. a. einen Third-Person-Fehler). Wie Barrufets join-roe-os seit 15.12.2026.
        if (service && !chatAllowed) await ChatMarker.RemoveAsync(client, 0, true, _log);
        Process game;
        try
        {
            var args = $"-language=en -garena -uid={uid} -server={serverIp}:{RoePaths.LobbyPort}";
            game = SteamOverlay.Active && SteamOverlay.CanHop(client, args)
                ? await SteamOverlay.StartWithoutAsync(client, args)
                : Process.Start(new ProcessStartInfo(Path.Combine(client, RoePaths.ClientExe))
                    { WorkingDirectory = client, UseShellExecute = true, Arguments = args })
                  ?? throw new InvalidOperationException(Loc.T("dlg_play_failed"));
        }
        catch
        {
            if (voiceOn) await VoiceService.RestoreAsync(client, 15, _log);
            if (chatMarker) await ChatMarker.RemoveAsync(client, 15, true, _log);
            throw;
        }
        _gameState(true);
        using var gameEnded = new CancellationTokenSource();
        // Läuft nebenher und fängt eigene Fehler selbst ab; bewusst ohne await
        var ended = gameEnded.Token;
        if (_connectionProblem is { } problem) _ = Task.Run(() => ConnectionWatch.RunAsync(serverIps, problem, ended));
        try
        {
            // Während des Spiels keine Abfragen und kein Neuzeichnen (Spielmodus): nur auf das Ende warten.
            // Die Serverzahlen holt der Launcher danach wieder.
            await game.WaitForExitAsync();
        }
        finally
        {
            gameEnded.Cancel();
            _gameState(false);
            if (voiceOn) await VoiceService.RestoreAsync(client, 15, _log);
            if (chatMarker) await ChatMarker.RemoveAsync(client, 15, true, _log);
        }
        return login.Name;
    }

    // ---------- Veränderte Spieldateien ----------
    // Kehrt zurück, wenn trotzdem gestartet werden soll; sonst Abbruch wie bei "Nein".
    private async Task AskChangedFilesAsync(List<string> found, string client, int appId)
    {
        var title = Loc.T("prompt_files_title");
        var text = GameFiles.Describe(found, client) + "\n\n";
        var repairable = await Task.Run(() =>
        {
            try { return CanRepair(found, client, appId); }
            catch (Exception ex) { Services.Log.Write("steam repair check: " + ex.Message); return false; }
        });
        if (!repairable)
        {
            if (!await _prompt.ConfirmAsync(title, text + Loc.T("prompt_start_anyway"), "", "")) throw new OperationCanceledException();
            return;
        }
        var choice = await _prompt.AskRepairAsync(title, text + Loc.T("prompt_repair"), Loc.T("btn_repair_steam"), Loc.T("btn_start_anyway"));
        if (choice == RepairChoice.StartAnyway) return;
        if (choice == RepairChoice.Repair) StartSteamValidate(appId, _log);
        throw new OperationCanceledException();
    }

    /// <summary>Kann Steam diese Abweichungen reparieren?</summary>
    public static bool CanRepair(List<string> found, string client, int appId) =>
        GameFiles.CanRepairInSteam(found, client, SteamLocator.FindInstalls(appId).Select(i => i.Path));

    /// <summary>Ist der Ordner eine Steam-Installation (für den Knopf in den Einstellungen)?</summary>
    public static bool IsSteamInstall(string client, int appId) =>
        GameFiles.IsSteamInstall(client, SteamLocator.FindInstalls(appId).Select(i => i.Path).Concat(SteamLocator.ManifestInstallDirs(appId)));

    /// <summary>Steam die Spieldateien prüfen lassen und das melden (auch für den Knopf in den Einstellungen).</summary>
    public static void StartSteamValidate(int appId, Action<string> log)
    {
        // UI-Testmodus: nichts Externes starten
        if (UiTestMode.Active) { UiTestMode.Log("STEAM REPAIR blocked (no external start in UI test mode)"); return; }
        try
        {
            ActivityLog.Sys($"steam://validate/{appId}");
            Process.Start(new ProcessStartInfo($"steam://validate/{appId}") { UseShellExecute = true });
            log(Loc.T("pf_repair_started"));
        }
        catch (Exception ex)
        {
            Services.Log.Write("steam validate: " + ex.Message);
            log(Loc.T("gf_verify", VoiceService.VerifyHint));
        }
    }

    // ---------- Firewall-Schritt eines Beitritts ----------
    private static bool _queryFailureAsked;

    // Ergebnis: Sollen die Adressen des Servers gespeichert werden? (macht der Aufrufer mit frisch geladenen Einstellungen)
    private async Task<bool> UpdateFirewallAsync(string client, RoeSettings settings, string server, List<string> serverIps, List<string>? listed, bool firewallOn)
    {
        var remoteIps = serverIps.Where(i => !i.StartsWith("127.")).ToList();
        // Firewall-Funktion aus und bekanntermaßen keine Regeln mehr vorhanden: gar nicht erst abfragen (kein PowerShell bei jedem Beitritt).
        if (!firewallOn && FirewallState.Read(client) == FirewallState.Clean)
        {
            return true;
        }
        var programs = await Task.Run(() => FirewallService.GamePrograms(client));
        var group = $"ROE2022-join-{RoePaths.GroupId(client)}";
        FwQuery q;
        try { q = await FirewallService.QueryAsync(programs, group); }
        catch (TimeoutException ex)
        {
            // Die Abfrage ist nur lesend. Hängt sie, darf das den Beitritt nicht stillschweigend abbrechen.
            _log(ex.Message);
            if (firewallOn && !await _prompt.ConfirmAsync(Loc.T("dlg_firewall"), ex.Message + "\n\n" + Loc.T("prompt_start_anyway"), "", ""))
                throw new OperationCanceledException();
            return !firewallOn;
        }
        catch (InvalidDataException ex)
        {
            // Abfrage fehlgeschlagen: nichts ändern und nicht als „keine Regeln“ merken. Mit eingeschalteter Firewall-Option
            // einmal je Programmstart nachfragen, danach nur noch melden.
            _log(ex.Message);
            if (firewallOn && !_queryFailureAsked)
            {
                if (!await _prompt.ConfirmAsync(Loc.T("dlg_firewall"), ex.Message + "\n\n" + Loc.T("prompt_start_anyway"), "", ""))
                    throw new OperationCanceledException();
                _queryFailureAsked = true;
            }
            return !firewallOn;
        }
        var folder = FirewallService.FolderRules(client, programs, q);
        bool localOnly = remoteIps.Count == 0;
        var games = FirewallService.RunningGame(programs);
        bool running = games.Count > 0;
        games.ForEach(p => p.Dispose());
        bool addressesDone = true;
        var plan = new FwPlan();

        if (!firewallOn)
        {
            if ((folder.Own.Count > 0 || folder.Other.Count > 0) && localOnly && running)
                _log(Loc.T("fw_log_running_keep"));
            else if (folder.Own.Count > 0 || folder.Other.Count > 0)
            {
                FirewallService.AssertGameClosed(programs);
                _log(Loc.T("fw_log_leftover"));
                try
                {
                    await FirewallService.RemoveRulesAsync(folder.Own.Concat(folder.Other));
                    if (folder.Fixed.Count == 0) FirewallState.Write(client, FirewallState.Clean);
                }
                catch (Exception ex) { _log(ex.Message); }
                plan.NeedsCheck = true; plan.RulesOn = false;
            }
            else if (folder.Fixed.Count > 0) { plan.NeedsCheck = true; plan.RulesOn = false; }
            else if (!q.Problems.Contains("svc")) FirewallState.Write(client, FirewallState.Clean);   // Dienst aus: Regeln sind nicht lesbar
        }
        else
        {
            FirewallState.Write(client, FirewallState.Rules);
            var trusted = FirewallService.TrustedServers(folder.Own);
            var mine = settings.Find(server);
            var wanted = FirewallService.TrustedUpdate(trusted, remoteIps, listed, mine?.Addresses ?? new(), settings.KeptAddresses(server), mine?.Ips ?? new());
            // Nur wenn noch gar keine Regeln da sind oder der Server mit den vorhandenen Regeln nicht erreichbar wäre,
            // braucht es den Administrator-Schritt. Weichen nur Extras ab (eine .exe mehr, eine nicht mehr benötigte
            // Adresse, Regeln vom Skript statt vom Launcher), bleibt alles, wie es ist.
            var hasRules = folder.Own.Count > 0 || folder.Other.Any(r => r.Group.StartsWith("ROE2022-", StringComparison.Ordinal));
            var needed = remoteIps.Concat(listed ?? new List<string>()).ToList();
            bool reachable = FirewallService.ServerReachable(folder, needed, out var unreachableWhy);
            bool current = hasRules && reachable;
            // Hat das Anlegen kürzlich nicht geklappt (Abfrage abgelehnt, PowerShell blockiert …) und gibt es keine Regeln,
            // die den Server sperren könnten: nicht bei jedem Start erneut fragen, sondern 7 Tage Ruhe.
            if (!current && !hasRules && FirewallState.FailedRecently(client))
            {
                _log(Loc.T("fw_log_skip_failed"));
                Services.Log.Write("firewall: skipped, last attempt failed " + FirewallState.FailedAt(client)?.ToString("u"));
                current = true;
            }
            else if (!current)
                Services.Log.Write("firewall: rules need an update: " + (!hasRules ? "no rules yet" : unreachableWhy));
            else if (!FirewallService.RulesCurrent(folder.Own, programs.Count, wanted) || folder.Other.Count > 0)
                Services.Log.Write("firewall: server reachable, extras differ (kept as they are): " + FirewallService.OutdatedReason(folder.Own, programs.Count, wanted, folder.Other));
            StepResult? step = null;
            if (!current && localOnly && running)
            {
                _log(Loc.T("fw_log_running_keep"));
                addressesDone = false;
            }
            else if (!current)
            {
                FirewallService.AssertGameClosed(programs);
                _log(Loc.T("fw_log_allowed", string.Join(", ", wanted)));
                var gone = trusted.Where(t => !wanted.Contains(t)).ToList();
                if (gone.Count > 0) _log(Loc.T("fw_log_removed_addr", string.Join(", ", gone)));
                var others = folder.Other.Where(r => r.Local).ToList();
                if (others.Count > 0) _log(Loc.T("fw_log_others", string.Join(", ", others.Select(r => r.DisplayName))));
                _log(Loc.T(FirewallService.IsAdministrator() ? "fw_log_admin_running" : "fw_log_admin_needed"));
                while (true)
                {
                    step = await FirewallService.SetFolderRulesAsync(programs, folder, wanted);
                    if (step.Ok || step.Reason is not ("declined" or "no-start")) break;
                    if (!await _prompt.ConfirmAsync(Loc.T("prompt_admin_title"), step.Note + "\n\n" + Loc.T("prompt_retry"), "", "")) break;
                }
                if (!step.Ok) addressesDone = false;
            }
            // Ausgeschaltete Windows-Firewall ist kein Fehler: ein zusammengefasster Hinweis statt mehrerer Warnungen.
            foreach (var line in FirewallService.DescribeProblems(q.Problems)) _log(line);
            foreach (var p in q.Others) _log(Loc.T("fw_log_otherfw", p, string.Join(", ", wanted)));
            // Die Nachprüfung (fehlende/abweichende Regeln) nur nach einem Administrator-Schritt; sonst nur Richtlinien-Sperren melden.
            if (q.Problems.Count == 0 && !(localOnly && running))
            {
                if (step != null) { plan.NeedsCheck = true; plan.Wanted = wanted; plan.RulesOn = true; plan.Step = step; }
                else if (folder.Fixed.Count > 0) { plan.NeedsCheck = true; plan.Wanted = wanted; plan.RulesOn = false; }
            }
        }

        if (plan.NeedsCheck)
        {
            FwCheck check;
            try { check = await FirewallService.CheckAsync(client, programs, plan.Wanted ?? Array.Empty<string>(), plan.RulesOn); }
            catch (Exception ex) when (ex is TimeoutException or InvalidDataException)
            {
                // Nur lesende Nachprüfung: hängt sie oder schlägt sie fehl, den Beitritt nicht blockieren, sondern melden.
                _log(ex.Message);
                return addressesDone;
            }
            if (check.Problems.Count > 0)
            {
                var text = Loc.T("fw_prompt_head") + "\n";
                if (plan.Step != null && plan.Step.Note != "") text += "\n" + plan.Step.Note + "\n";
                text += "\n" + string.Join("\n", check.Problems.Take(5).Select(p => "• " + p));
                if (check.Problems.Count > 5) text += "\n• " + Loc.T("fw_prompt_more", check.Problems.Count - 5);
                text += "\n\n" + FirewallService.Advice(check) + "\n\n" + Loc.T("prompt_start_anyway");
                if (plan.Step != null && !check.Problems.Any(p => p.StartsWith(Loc.T("fw_where_policy"), StringComparison.Ordinal)))
                {
                    // Das Anlegen hat nicht geklappt: einmal klar fragen, dann 7 Tage nicht mehr
                    FirewallState.MarkFailed(client);
                    text = Loc.T("fw_failed_head") + "\n\n" + string.Join("\n", check.Problems.Take(3).Select(p => "• " + p)) + "\n\n" + Loc.T("fw_failed_choice");
                    if (await _prompt.ConfirmAsync(Loc.T("dlg_firewall"), text, Loc.T("fw_btn_off"), Loc.T("fw_btn_later")))
                    {
                        var fresh = RoeSettings.Load();
                        fresh.Firewall = false;
                        fresh.Save();
                        _log(Loc.T("fw_log_turned_off"));
                    }
                    return addressesDone;
                }
                if (!await _prompt.ConfirmAsync(Loc.T("dlg_firewall"), text, "", "")) throw new OperationCanceledException();
            }
            else if (plan.Step != null) FirewallState.ClearFailed(client);
        }
        return addressesDone;
    }
}

/// <summary>Konten-Backup im selben Format wie join-roe-os.cmd/.py.</summary>
public static class BackupService
{
    private const string Format = "roe-join-accounts";

    private static bool ValidAddress(string a) => a != "" && a.Length <= 255 && Regex.IsMatch(a, @"^[A-Za-z0-9._:\[\]-]+$") && !Regex.IsMatch(a, @"^\.+$");

    public static (int Servers, int Accounts) Export(RoeSettings s, string file)
    {
        var rows = new List<object>();
        int accounts = 0;
        foreach (var sv in s.Servers)
        {
            var folder = RoePaths.AccountFolder(sv.Address);
            var pin = AccountStore.ReadPin(folder) ?? "";
            var list = AccountStore.Read(folder).Select(a => new { name = a.Name, token = a.Token, last_used = a.LastUsed }).ToList();
            if (list.Count == 0 && pin == "") continue;
            accounts += list.Count;
            rows.Add(new { address = sv.Address, name = sv.Name, pin, accounts = list });
        }
        File.WriteAllText(file, JsonSerializer.Serialize(new { format = Format, version = 1, servers = rows }, new JsonSerializerOptions { WriteIndented = true }), new System.Text.UTF8Encoding(false));
        return (rows.Count, accounts);
    }

    public static async Task<(int Added, int Updated, List<string> Skipped)> ImportAsync(RoeSettings s, string file, IPrompt prompt)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var f) || f.GetString() != Format ||
            !root.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.Number || v.GetInt64() < 1)
            throw new InvalidDataException(Loc.T("err_reply", "format"));
        int added = 0, updated = 0; var skipped = new List<string>();
        if (!root.TryGetProperty("servers", out var servers) || servers.ValueKind != JsonValueKind.Array) return (0, 0, skipped);
        foreach (var sv in servers.EnumerateArray())
        {
            var address = (sv.TryGetProperty("address", out var ad) ? ad.GetString() ?? "" : "").Trim();
            if (!ValidAddress(address)) continue;
            var folder = RoePaths.AccountFolder(address);
            var pin = (sv.TryGetProperty("pin", out var pn) ? pn.GetString() ?? "" : "").Trim().ToLowerInvariant();
            if (pin != "" && !Regex.IsMatch(pin, "^[0-9a-f]{64}$")) pin = "";
            var mine = AccountStore.ReadPin(folder);
            if (pin != "" && mine != null && !mine.Equals(pin, StringComparison.OrdinalIgnoreCase))
            {
                if (!await prompt.ConfirmAsync(Loc.T("prompt_cert_title"), Loc.T("prompt_cert", address), "", ""))
                { skipped.Add(address); continue; }
            }
            var list = AccountStore.Read(folder);
            bool changed = false;
            if (sv.TryGetProperty("accounts", out var accs) && accs.ValueKind == JsonValueKind.Array)
                foreach (var a in accs.EnumerateArray())
                {
                    var token = a.TryGetProperty("token", out var t) ? t.GetString() ?? "" : "";
                    if (!Regex.IsMatch(token, "^[0-9a-f]{64}$")) continue;
                    var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    if (name == "" || name.Length > 24 || Regex.IsMatch(name, @"[\x00-\x1f]")) name = "?";
                    long last = 0; if (a.TryGetProperty("last_used", out var l) && l.ValueKind == JsonValueKind.Number) l.TryGetInt64(out last);
                    var nw = new RoeAccount { Name = name, Token = token, LastUsed = last };
                    var same = list.FirstOrDefault(x => x.Token == token || (name != "?" && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)));
                    if (same == null) { list.Add(nw); added++; changed = true; continue; }
                    if (same.LastUsed < last) { list[list.IndexOf(same)] = nw; updated++; changed = true; }
                }
            if (changed) AccountStore.Save(folder, list);
            if (pin != "") AccountStore.WritePin(folder, pin);
            var name2 = Addr.CleanName(sv.TryGetProperty("name", out var nm) ? nm.GetString() : "");
            var entry = s.Find(address);
            if (entry == null)
                s.Servers.Add(new RoeServer { Address = address, LastUsed = list.Count == 0 ? 0 : list.Max(x => x.LastUsed), Name = name2 });
            else if (name2 != "" && entry.Name == "") entry.Name = name2;
        }
        s.Servers = s.Servers.OrderByDescending(x => x.LastUsed).ToList();
        s.Save();
        return (added, updated, skipped);
    }
}

/// <summary>
/// Merkt sich je Spielordner, ob der Launcher Firewall-Regeln angelegt haben könnte. Nur so kann er bei ausgeschalteter
/// Firewall-Funktion die PowerShell-Abfrage überspringen und trotzdem alte Regeln einmal aufräumen. Unbekannt = abfragen.
/// </summary>
public static class FirewallState
{
    public const string Clean = "clean", Rules = "rules";

    private static string File(string client) =>
        Path.Combine(Services.AppPaths.ConfigDir, "firewall", RoePaths.GroupId(client) + ".state");

    public static string Read(string client)
    {
        try { return System.IO.File.Exists(File(client)) ? System.IO.File.ReadAllText(File(client)).Trim() : ""; } catch { return ""; }
    }

    private static string FailFile(string client) =>
        Path.Combine(Services.AppPaths.ConfigDir, "firewall", RoePaths.GroupId(client) + ".failed");

    /// <summary>Zeitpunkt des letzten fehlgeschlagenen Anlegens der Regeln (oder null).</summary>
    public static DateTime? FailedAt(string client)
    {
        try { return System.IO.File.Exists(FailFile(client)) && long.TryParse(System.IO.File.ReadAllText(FailFile(client)).Trim(), out var t) ? DateTimeOffset.FromUnixTimeSeconds(t).UtcDateTime : null; }
        catch { return null; }
    }

    public static bool FailedRecently(string client) => FailedAt(client) is { } t && DateTime.UtcNow - t < TimeSpan.FromDays(7);

    public static void MarkFailed(string client)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FailFile(client))!);
            System.IO.File.WriteAllText(FailFile(client), DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
            ActivityLog.Disk($"write {FailFile(client)}");
        }
        catch (Exception ex) { Services.Log.Write("firewall state: " + ex.Message); }
    }

    /// <summary>Nach erfolgreichem Anlegen oder wenn der Spieler die Firewall-Funktion neu einschaltet.</summary>
    public static void ClearFailed(string client)
    {
        try { if (System.IO.File.Exists(FailFile(client))) System.IO.File.Delete(FailFile(client)); } catch { }
    }

    public static void Write(string client, string state)
    {
        try
        {
            if (Read(client) == state) return;
            Directory.CreateDirectory(Path.GetDirectoryName(File(client))!);
            System.IO.File.WriteAllText(File(client), state);
            ActivityLog.Disk($"write {File(client)} ({state})");
        }
        catch (Exception ex) { Services.Log.Write("firewall state: " + ex.Message); }
    }
}
