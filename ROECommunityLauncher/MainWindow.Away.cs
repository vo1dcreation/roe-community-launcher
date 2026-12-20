using System.Runtime.InteropServices;
using System.Windows.Threading;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// „Abwesend“ in der Freundesliste: Windows meldet, wann zuletzt Maus oder Tastatur benutzt wurden (auch während das
/// Spiel läuft). Nach <see cref="AwayAfter"/> ohne Eingabe meldet der Launcher „abwesend“ an das Support-Backend, bei der
/// nächsten Eingabe wieder „da“. Gesendet wird nur beim Wechsel und alle 5 Minuten zum Auffrischen, solange man weg ist.
/// Online/offline selbst kommt weiter vom Spielserver; „abwesend“ ist nur ein Zusatz. Abschaltbar in den Einstellungen.
/// </summary>
public partial class MainWindow
{
    private static readonly TimeSpan AwayAfter = TimeSpan.FromMinutes(10);
    private readonly DispatcherTimer _awayTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private HashSet<string> _friendAway = new(StringComparer.OrdinalIgnoreCase);
    private bool _awayOn;
    private string _awayWho = "";
    private RmIdentity? _awayWhoId;
    private DateTime _awaySentAt = DateTime.MinValue;

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint cbSize; public uint dwTime; }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInputInfo plii);

    /// <summary>Zeit seit der letzten Maus- oder Tastatureingabe in dieser Windows-Sitzung.</summary>
    private static TimeSpan IdleTime()
    {
        var info = new LastInputInfo { cbSize = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
        return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.dwTime));
    }

    private void InitAway()
    {
        _awayTimer.Tick += async (_, _) => await UpdateAwayAsync();
        _awayTimer.Start();
        Closed += (_, _) =>
        {
            if (!_awayOn || _awayWhoId is not { } w) return;
            try { Task.WhenAny(Task.Run(() => SolitaireService.AwayAsync(_cfg.SupportUrl!, w, false)), Task.Delay(1500)).Wait(); }
            catch (Exception ex) { Log.Write("away: " + ex.Message); }
        };
    }

    private async Task UpdateAwayAsync()
    {
        if (!SolOnline || SolWho is not { } who) return;
        var key = who.Server + "|" + who.Name;
        // Konto gewechselt: das alte nicht abwesend stehen lassen
        if (_awayOn && key != _awayWho)
        {
            _awayOn = false;
            if (_awayWhoId is { } old)
            {
                try { await SolitaireService.AwayAsync(_cfg.SupportUrl!, old, false); }
                catch (Exception ex) { Log.Write("away: " + ex.Message); }
            }
        }
        var away = _u.ShowAway && IdleTime() >= AwayAfter;
        if (away == _awayOn && (!away || DateTime.UtcNow - _awaySentAt < TimeSpan.FromMinutes(5))) return;
        _awayOn = away;
        _awayWho = key;
        _awayWhoId = who;
        _awaySentAt = DateTime.UtcNow;
        try { await SolitaireService.AwayAsync(_cfg.SupportUrl!, who, away); }
        catch (Exception ex) { Log.Write("away: " + ex.Message); }
    }
}
