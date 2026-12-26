using System.Windows;
using ROECommunityLauncher.Models;
using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Umbenennungen im Spiel (ROE-OS-Protokoll 1.1, wie Barrufets join-roe-os): Der Launcher fragt den Server nach dem
/// aktuellen Namen jedes gespeicherten Kontos (NAME &lt;token&gt;) und übernimmt ihn. Das passiert nach dem Start, nach
/// jedem Spiel und beim Zurückkehren ins Fenster (höchstens einmal pro Minute). Profil, Avatar, Belohnungen, Postfach
/// und Co. zieht die Support-Seite dabei auf den neuen Namen um (api/profile.php, rename).
/// </summary>
public partial class MainWindow
{
    private DateTime _namesAt = DateTime.MinValue;
    private bool _namesBusy;

    private void InitNames()
    {
        Activated += async (_, _) =>
        {
            if (!IsInitialized || _gameRunning || DateTime.UtcNow - _namesAt < TimeSpan.FromMinutes(1)) return;
            await RefreshNamesAsync();
        };
        Loaded += async (_, _) => await RefreshNamesAsync();
    }

    /// <summary>Aktuelle Namen vom Server holen; bei einer Änderung speichern, Daten umziehen und die Liste neu laden.</summary>
    private async Task RefreshNamesAsync()
    {
        var sv = SelectedServer;
        if (_namesBusy || _busy || sv == null) return;
        _namesBusy = true; _namesAt = DateTime.UtcNow;
        try
        {
            var folder = RoePaths.AccountFolder(sv.Address);
            var accounts = AccountStore.Read(folder);
            if (!accounts.Any(a => a.Token != "")) return;
            var ips = await PlayService.ResolveIpsAsync(PlayService.ServerHost(sv.Address));
            var renamed = new List<(string Old, string New, string Token)>();
            foreach (var a in accounts.Where(a => a.Token != ""))
            {
                var reply = await AccountClient.InvokeAsync(ips[0], folder, $"NAME {a.Token}");
                if (reply == null || !(reply.StartsWith("OK ", StringComparison.Ordinal) || reply.StartsWith("DENIED", StringComparison.Ordinal))) break;   // keine Antwort oder Limit
                var name = reply.StartsWith("OK ", StringComparison.Ordinal) ? reply[3..].Trim() : "";
                if (name == "" || name == a.Name || name.Length > 40 || name.Any(char.IsControl)) continue;
                renamed.Add((a.Name, name, a.Token));
                a.Name = name;
            }
            if (renamed.Count > 0 && SelectedServer?.Address == sv.Address)
            {
                // Konten neu lesen (z. B. neu angelegtes Konto während der Abfrage) und nur Namen per Token übernehmen
                var fresh = AccountStore.Read(folder);
                var applied = new List<(string Old, string New, string Token)>();
                foreach (var r in renamed)
                {
                    var f = fresh.FirstOrDefault(x => x.Token == r.Token);
                    if (f == null || f.Name == r.New) continue;
                    f.Name = r.New;
                    applied.Add(r);
                }
                if (applied.Count > 0)
                {
                    AccountStore.Save(folder, fresh);
                    foreach (var (old, @new, _) in applied)
                    {
                        AddLog(Loc.T("acct_renamed", old, @new));
                        Log.Write($"account renamed: {old} -> {@new}");
                        _avatars.Carry(sv.Address, old, @new);
                        _u.PendingRenames.Add(new PendingRename { Server = AvatarService.ServerKey(sv.Address), Old = old, New = @new });
                    }
                    SettingsService.Save(_u);
                    // Alles, was am alten Namen hing, neu laden
                    _myProfile = null; _myProfileKey = "";
                    LoadAccounts();
                }
            }
        }
        catch (Exception ex) { Log.Write("names: " + ex.Message); }
        finally
        {
            _namesBusy = false;
            _ = SendPendingRenamesAsync();   // außerhalb von _namesBusy: eine langsame Support-Seite hält „Spielen“ nicht auf
        }
    }

    private bool _renamesSending;

    /// <summary>Gemerkte Umbenennungen an die Support-Seite senden. Nur Erfolg und die endgültigen Antworten „owner“, „taken“, „input“ beenden den Eintrag.</summary>
    private async Task SendPendingRenamesAsync()
    {
        if (_renamesSending) return;
        _renamesSending = true;
        try
        {
            var blocked = new List<PendingRename>();   // fehlgeschlagen: diese Kette später erneut, andere weiter senden
            foreach (var p in _u.PendingRenames.ToList())
            {
                if (blocked.Any(b => b.Server == p.Server && b.New == p.Old)) { blocked.Add(p); continue; }
                // Konto über den Namen finden; wurde es danach nochmal umbenannt, der Kette folgen
                var name = p.New;
                foreach (var q in _u.PendingRenames.SkipWhile(x => x != p).Skip(1).Where(x => x.Server == p.Server))
                    if (q.Old == name) name = q.New;
                var token = AccountStore.Read(RoePaths.AccountFolder(p.Server)).FirstOrDefault(a => a.Token != "" && a.Name == name)?.Token;
                if (token != null)
                {
                    var r = await ProfileService.RenameAsync(_cfg.SupportUrl, p.Server, p.Old, p.New, AvatarService.Fingerprint(p.Server, token));
                    if (r != "") Log.Write($"rename on support site: {r}");
                    if (r is not ("" or "owner" or "taken" or "input")) { blocked.Add(p); continue; }   // später erneut
                    if (r == "") { _myProfile = null; _myProfileKey = ""; await RefreshMailCountAsync(false); }   // Profil unter dem neuen Namen neu laden
                }
                _u.PendingRenames.Remove(p);   // erledigt oder Konto nicht mehr vorhanden
                SettingsService.Save(_u);
                // Der Avatar wurde evtl. schon vor dem Umzug abgefragt (dann leer): jetzt den endgültigen Stand holen
                if (SelectedServer is { } cur && AvatarService.ServerKey(cur.Address) == p.Server) _avatars.Reload(p.Server, name);
            }
        }
        catch (Exception ex) { Log.Write("names: " + ex.Message); }
        finally { _renamesSending = false; }
    }
}
