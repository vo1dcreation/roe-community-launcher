using System.Windows;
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
            if (renamed.Count == 0 || SelectedServer != sv) return;
            AccountStore.Save(folder, accounts);
            foreach (var (old, @new, token) in renamed)
            {
                AddLog(Loc.T("acct_renamed", old, @new));
                Log.Write($"account renamed: {old} -> {@new}");
                var r = await ProfileService.RenameAsync(_cfg.SupportUrl, AvatarService.ServerKey(sv.Address), old, @new, AvatarService.Fingerprint(sv.Address, token));
                if (r != "") Log.Write($"rename on support site: {r}");
            }
            // Alles, was am alten Namen hing, neu laden
            _myProfile = null; _myProfileKey = "";
            LoadAccounts();
        }
        catch (Exception ex) { Log.Write("names: " + ex.Message); }
        finally { _namesBusy = false; }
    }
}
