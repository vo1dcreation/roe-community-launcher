using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Gemeinsamer HTTP-Handler mit „Happy Eyeballs“ (RFC 8305, vereinfacht): Hat ein Host IPv6- und IPv4-Adressen, startet
/// der Verbindungsaufbau über IPv6 und nach 300 ms zusätzlich über IPv4; die erste Verbindung gewinnt.
/// Grund: Browser machen das von sich aus, .NET probiert die Adressen nacheinander. Antwortet ein Server (oder das Netz
/// des Spielers) über IPv6 nicht, hing jede Anfrage bis zur Zeitüberschreitung, so geschehen beim Umzug von ROE-OS
/// auf roe-os.de (A- und AAAA-Eintrag): Rangliste und Matches luden nicht, im Browser ging alles.
/// </summary>
public static class NetHandler
{
    private static readonly TimeSpan Stagger = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(8);

    /// <summary>Im UI-Testmodus (<see cref="UiTestMode"/>) kein Netz, sondern <see cref="FixtureHttpHandler"/>; sonst wie immer.</summary>
    public static HttpMessageHandler Create(bool redirects = true) => UiTestMode.Active ? new FixtureHttpHandler() : new SocketsHttpHandler
    {
        AllowAutoRedirect = redirects,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = ConnectTimeout,
        ConnectCallback = ConnectAsync,
    };

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext ctx, CancellationToken ct)
    {
        var host = ctx.DnsEndPoint.Host;
        var port = ctx.DnsEndPoint.Port;
        IPAddress[] all = IPAddress.TryParse(host, out var lit) ? [lit] : await Dns.GetHostAddressesAsync(host, ct);
        // Abwechselnd ordnen (v6, v4, v6, …), wie es RFC 8305 vorschlägt
        var v6 = all.Where(a => a.AddressFamily == AddressFamily.InterNetworkV6).ToList();
        var v4 = all.Where(a => a.AddressFamily == AddressFamily.InterNetwork).ToList();
        var order = new List<IPAddress>();
        for (var i = 0; i < Math.Max(v6.Count, v4.Count); i++)
        {
            if (i < v6.Count) order.Add(v6[i]);
            if (i < v4.Count) order.Add(v4[i]);
        }
        if (order.Count == 0) throw new SocketException((int)SocketError.HostNotFound);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var attempts = new List<Task<Socket>>();
        Exception? last = null;
        for (var i = 0; i < order.Count || attempts.Count > 0;)
        {
            if (i < order.Count) attempts.Add(TryAsync(order[i++], port, cts.Token));
            // Auf einen Erfolg warten, höchstens bis zum nächsten gestaffelten Versuch
            var delay = i < order.Count ? Task.Delay(Stagger, cts.Token) : null;
            while (attempts.Count > 0)
            {
                var done = delay == null ? await Task.WhenAny(attempts) : await Task.WhenAny(attempts.Append(delay));
                if (done == delay) break;
                var t = (Task<Socket>)done;
                attempts.Remove(t);
                if (t.IsCompletedSuccessfully)
                {
                    cts.Cancel();   // übrige Versuche abbrechen
                    foreach (var other in attempts) _ = other.ContinueWith(o => { if (o.IsCompletedSuccessfully) o.Result.Dispose(); }, TaskScheduler.Default);
                    return new NetworkStream(t.Result, ownsSocket: true);
                }
                last = t.Exception?.InnerException ?? last;
                if (delay != null) break;   // Fehlschlag: sofort nächste Adresse probieren
            }
            if (i >= order.Count && attempts.Count == 0) break;
        }
        ct.ThrowIfCancellationRequested();
        throw last ?? new SocketException((int)SocketError.TimedOut);
    }

    private static async Task<Socket> TryAsync(IPAddress ip, int port, CancellationToken ct)
    {
        var s = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try { await s.ConnectAsync(new IPEndPoint(ip, port), ct); return s; }
        catch { s.Dispose(); throw; }
    }
}
