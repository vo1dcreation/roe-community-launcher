using System.Net;
using System.Net.NetworkInformation;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Eigene kurze Verbindungen des Launchers zum Lobby-Port (Ping, Diagnose, Namensmeldung) kennzeichnen, damit die
/// Verbindungsprüfung sie nicht für die des Spiels hält (die Windows-Tabelle nennt hier keinen Prozess).
/// </summary>
public static class OwnLobbyProbes
{
    private static int _active, _started;

    public static (int Active, int Started) Stamp => (Volatile.Read(ref _active), Volatile.Read(ref _started));

    public static IDisposable Begin()
    {
        Interlocked.Increment(ref _active);
        Interlocked.Increment(ref _started);
        return new Probe();
    }

    private sealed class Probe : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) Interlocked.Decrement(ref _active); }
    }
}

/// <summary>
/// Prüft nach dem Spielstart, ob überhaupt eine Verbindung zum Lobby-Port des Servers steht. Liest nur die
/// Verbindungstabelle von Windows: kein Zugriff auf das Spiel, kein Netzwerkverkehr.
/// </summary>
public static class ConnectionWatch
{
    public enum Step { Stop, Connected, Wait, Warn }

    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(180);

    public static Step Decide(bool connectionSeen, bool gameRunning, TimeSpan elapsed, bool warned) =>
        connectionSeen ? Step.Connected
        : !gameRunning ? Step.Stop
        : !warned && elapsed >= Limit ? Step.Warn
        : Step.Wait;

    /// <summary>
    /// Läuft, bis eine Verbindung zu sehen ist oder <paramref name="gameEnded"/> ausgelöst wird.
    /// <paramref name="problem"/>: true = nach 3 Minuten noch keine (einmal), false = Hinweis wieder entfernen.
    /// </summary>
    public static async Task RunAsync(IReadOnlyCollection<string> serverIps, Action<bool> problem, CancellationToken gameEnded)
    {
        var warned = false;
        try
        {
            var servers = RemoteServers(serverIps);
            if (servers.Count == 0) return;   // Server auf dem eigenen Rechner: nichts zu prüfen
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(warned ? 15 : 5), gameEnded);
                if (Connected(servers) is not { } seen) continue;
                var step = Decide(seen, !gameEnded.IsCancellationRequested, clock.Elapsed, warned);
                if (step is Step.Connected or Step.Stop) return;
                if (step == Step.Warn) { warned = true; problem(true); }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Write("connection watch: " + ex.Message); }
        finally
        {
            if (warned)
                try { problem(false); } catch (Exception ex) { Log.Write("connection watch: " + ex.Message); }
        }
    }

    private static HashSet<IPAddress> RemoteServers(IEnumerable<string> ips)
    {
        var own = NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).ToHashSet();
        var result = new HashSet<IPAddress>();
        foreach (var s in ips)
            if (IPAddress.TryParse(s, out var ip) && !IPAddress.IsLoopback(ip) && !ip.Equals(IPAddress.Any) && !own.Contains(ip))
                result.Add(ip);
        return result;
    }

    /// <summary>null = gerade nicht beurteilbar, weil der Launcher selbst eine Verbindung dorthin offen hatte.</summary>
    private static bool? Connected(HashSet<IPAddress> servers)
    {
        var before = OwnLobbyProbes.Stamp;
        var found = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections().Any(c =>
            c.State == TcpState.Established && c.RemoteEndPoint.Port == RoePaths.LobbyPort
            && servers.Contains(c.RemoteEndPoint.Address.IsIPv4MappedToIPv6 ? c.RemoteEndPoint.Address.MapToIPv4() : c.RemoteEndPoint.Address));
        var after = OwnLobbyProbes.Stamp;
        return before.Active == 0 && after.Active == 0 && before.Started == after.Started ? found : null;
    }
}
