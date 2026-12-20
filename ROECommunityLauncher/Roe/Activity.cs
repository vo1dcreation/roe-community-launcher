using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher.Roe;

public enum ActivityKind { Net, File, System }

public sealed record ActivityEntry(DateTime Time, ActivityKind Kind, string Text)
{
    public override string ToString() => $"[{Time:HH:mm:ss}] {Kind.ToString().ToUpperInvariant(),-6} {Text}";
}

/// <summary>
/// Jede Netzwerkverbindung, Dateiänderung und Systemaktion des Launchers landet hier (und in launcher.log).
/// Zugangsschlüssel und Passwörter werden nie protokolliert: bei Account-Befehlen steht nur der Befehlsname.
/// </summary>
public static class ActivityLog
{
    private static readonly List<ActivityEntry> Items = new();
    private static readonly object Gate = new();
    public static event Action<ActivityEntry>? Added;

    public static void Net(string text) => Add(ActivityKind.Net, text);
    public static void Disk(string text) => Add(ActivityKind.File, text);
    public static void Sys(string text) => Add(ActivityKind.System, text);

    public static void Add(ActivityKind kind, string text)
    {
        var e = new ActivityEntry(DateTime.Now, kind, text);
        lock (Gate) { Items.Add(e); if (Items.Count > 1000) Items.RemoveAt(0); }
        Services.Log.Write($"{kind}: {text}");
        Added?.Invoke(e);
    }

    public static List<ActivityEntry> Snapshot() { lock (Gate) return Items.ToList(); }
}

/// <summary>Verbindungsdiagnose: DNS, Ping, Ports 8001/8002, TLS und Account-Dienst eines Servers.</summary>
public static class ServerDiagnostics
{
    private static async Task<(bool Ok, long Ms, string Error, bool Refused)> TcpAsync(string ip, int port)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var tcp = new TcpClient();
            using var cts = new CancellationTokenSource(4000);
            await tcp.ConnectAsync(ip, port, cts.Token);
            return (true, sw.ElapsedMilliseconds, "", false);
        }
        catch (OperationCanceledException) { return (false, 0, Loc.T("diag_e_timeout"), false); }
        catch (SocketException ex)
        {
            return ex.SocketErrorCode switch
            {
                SocketError.ConnectionRefused => (false, 0, Loc.T("diag_e_refused"), true),
                SocketError.HostUnreachable or SocketError.NetworkUnreachable => (false, 0, Loc.T("diag_e_unreach"), false),
                SocketError.TimedOut => (false, 0, Loc.T("diag_e_timeout"), false),
                _ => (false, 0, ex.SocketErrorCode.ToString(), false)
            };
        }
        catch (Exception ex) { return (false, 0, ex.Message, false); }
    }

    public static async Task RunAsync(string server, Action<string> report)
    {
        if (UiTestMode.Active) { UiTestMode.Log("DIAGNOSTICS skipped (no network in UI test mode)"); report("UI test mode: network diagnostics are skipped."); return; }
        string host;
        try { host = PlayService.ServerHost(server); }
        catch (Exception ex) { report("✘ " + ex.Message); return; }

        report(Loc.T("diag_server", server));
        ActivityLog.Net($"diagnostics: DNS lookup {host}");
        List<IPAddress> all;
        try
        {
            if (IPAddress.TryParse(host, out var literal)) all = new List<IPAddress> { literal };
            else
            {
                var lookup = Dns.GetHostAddressesAsync(host);
                if (await Task.WhenAny(lookup, Task.Delay(6000)) != lookup) { report(Loc.T("diag_dns_timeout", host)); return; }
                all = (await lookup).ToList();
            }
        }
        catch (SocketException ex) { report(Loc.T("diag_dns_fail", host, ex.SocketErrorCode)); return; }
        report(Loc.T("diag_dns_ok", host, string.Join(", ", all.Select(a => a.ToString()))));
        var v4 = all.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToList();
        if (v4.Count == 0) { report(Loc.T("diag_ipv6")); return; }
        var ip = v4[0];

        ActivityLog.Net($"diagnostics: ping {ip}");
        bool pingOk = false;
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(ip, 3000);
            pingOk = reply.Status == IPStatus.Success;
            report(pingOk ? Loc.T("diag_ping_ok", ip, reply.RoundtripTime) : Loc.T("diag_ping_fail", ip, reply.Status));
        }
        catch (Exception ex) { report(Loc.T("diag_ping_fail", ip, ex.Message)); }

        ActivityLog.Net($"diagnostics: TCP {ip}:{RoePaths.LobbyPort}, {ip}:{RoePaths.AccountPort}");
        var lobby = await TcpAsync(ip, RoePaths.LobbyPort);
        report(lobby.Ok ? Loc.T("diag_tcp_ok", Loc.T("diag_lobby"), ip, RoePaths.LobbyPort, lobby.Ms)
                        : Loc.T("diag_tcp_fail", Loc.T("diag_lobby"), ip, RoePaths.LobbyPort, lobby.Error));
        var acct = await TcpAsync(ip, RoePaths.AccountPort);
        report(acct.Ok ? Loc.T("diag_tcp_ok", Loc.T("diag_account"), ip, RoePaths.AccountPort, acct.Ms)
                       : Loc.T("diag_tcp_fail", Loc.T("diag_account"), ip, RoePaths.AccountPort, acct.Error));

        if (acct.Ok)
        {
            try
            {
                var folder = RoePaths.AccountFolder(server);
                var info = await AccountClient.InvokeAsync(ip, folder, "INFO");
                if (info != null && info.StartsWith("OK ")) report(Loc.T("diag_tls_ok", AccountClient.FormatInfo(info)));
                else report(Loc.T("diag_tls_bad", AccountClient.SafeName(info ?? Loc.T("diag_none"))));
                // Rohdaten der Regionen, z. B. "OK 1,normal,22,1,7,EU,up,training-fpp:1 …" zum Abgleich mit anderen Clients
                var stats = await AccountClient.InvokeAsync(ip, folder, "STATS");
                if (stats != null)
                {
                    var raw = new string(stats.Where(c => !char.IsControl(c)).ToArray());
                    report(Loc.T("diag_stats_raw", raw.Length > 600 ? raw[..600] + "…" : raw));
                }
                var version = await AccountClient.InvokeAsync(ip, folder, "VERSION");
                try { var n = AccountClient.VersionNotice(version); if (n != null) report("ℹ " + n); }
                catch (InvalidOperationException ex) { report("✘ " + ex.Message); }
            }
            catch (Exception ex) { report(Loc.T("diag_tls_err", ex.Message)); }
        }

        if (lobby.Ok && acct.Ok) { report(Loc.T("diag_all_ok")); return; }

        ActivityLog.Net($"diagnostics: TCP {ip}:443 (control test)");
        var control = await TcpAsync(ip, 443);
        report(control.Ok ? Loc.T("diag_control_ok") : Loc.T("diag_control_fail", control.Error));
        report(Loc.T("diag_eval"));
        if (lobby.Refused || acct.Refused) report(Loc.T("diag_refused"));
        else if (pingOk && control.Ok) report(Loc.T("diag_server_side"));
        else if (pingOk) report(Loc.T("diag_tcp_dropped"));
        else report(Loc.T("diag_nothing"));
        report(Loc.T("diag_cmp", host, RoePaths.LobbyPort));
    }
}
