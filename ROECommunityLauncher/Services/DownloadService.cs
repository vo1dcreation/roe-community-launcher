using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ROECommunityLauncher.Models;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Manifest-basierter Downloader (HTTPS, fortsetzbar, SHA-256-geprueft, signiertes Manifest).
/// Das Modul ist nur nutzbar, wenn (1) in launcher.json aktiviert, (2) Manifest signiert und
/// (3) im Manifest "distributionAuthorized": true gesetzt ist. Es enthaelt selbst keine Quelle.
/// </summary>
public static class DownloadService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient(NetHandler.Create()) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 16 * 1024 * 1024 };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("ROECommunityLauncher/0.3");
        return c;
    }

    public static (bool Ok, string Reason) Evaluate(LauncherConfig c)
    {
        if (!c.DownloadEnabled)
            return (false, Loc.T("dl_disabled"));
        if (!Uri.TryCreate(c.ManifestUrl, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps)
            return (false, Loc.T("dl_disabled"));
        if (string.IsNullOrWhiteSpace(c.ManifestPublicKey))
            return (false, Loc.T("dl_disabled"));
        return (true, "");
    }

    /// <summary>Verhindert Path-Traversal: das Ergebnis liegt garantiert unterhalb von root.</summary>
    public static string SafeCombine(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains(':'))
            throw new InvalidDataException(Loc.T("dl_err_manifest", relative));
        var parts = relative.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(p => p == ".." || p == "."))
            throw new InvalidDataException(Loc.T("dl_err_manifest", relative));

        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(rootFull, Path.Combine(parts)));
        if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Loc.T("dl_err_manifest", relative));
        return full;
    }

    public static async Task<ReleaseManifest> FetchManifestAsync(LauncherConfig cfg, CancellationToken ct)
    {
        var gate = Evaluate(cfg);
        if (!gate.Ok) throw new InvalidOperationException(gate.Reason);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(30));

        ActivityLog.Net($"HTTPS: {new Uri(cfg.ManifestUrl).Host} · Manifest und Signatur");
        var bytes = await Http.GetByteArrayAsync(cfg.ManifestUrl, cts.Token);
        var sig = await Http.GetStringAsync(cfg.ManifestUrl + ".sig", cts.Token);

        if (!ManifestVerifier.Verify(bytes, sig, cfg.ManifestPublicKey))
            throw new InvalidDataException(Loc.T("dl_err_signature"));

        var m = JsonSerializer.Deserialize<ReleaseManifest>(bytes, Json.Options)
                ?? throw new InvalidDataException(Loc.T("dl_err_manifest", "empty"));

        if (!m.DistributionAuthorized)
            throw new InvalidOperationException(Loc.T("dl_err_manifest", "distributionAuthorized=false"));
        if (m.Files.Count == 0)
            throw new InvalidDataException(Loc.T("dl_err_manifest", "no files"));

        foreach (var f in m.Files)
        {
            SafeCombine(Path.GetTempPath(), f.Path); // wirft bei unsicheren Pfaden
            if (f.Size < 0 || f.Sha256.Length != 64) throw new InvalidDataException(Loc.T("dl_err_manifest", f.Path));
            var url = ResolveUrl(m, f);
            if (url.Scheme != Uri.UriSchemeHttps) throw new InvalidDataException($"Nur HTTPS erlaubt: {f.Path}");
        }
        return m;
    }

    private static Uri ResolveUrl(ReleaseManifest m, ManifestFile f)
    {
        if (!string.IsNullOrWhiteSpace(f.Url)) return new Uri(f.Url, UriKind.Absolute);
        var segs = f.Path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString);
        return new Uri(m.BaseUrl.TrimEnd('/') + "/" + string.Join('/', segs), UriKind.Absolute);
    }

    private sealed class Tracker
    {
        public long Done, Session, Total;
        public string File = "";
        public int Index, Count;
        public Stopwatch Sw = Stopwatch.StartNew();
        public IProgress<DownloadProgress>? P;
        private DateTime _last = DateTime.MinValue;

        public void Report(bool force = false)
        {
            if (!force && (DateTime.UtcNow - _last).TotalMilliseconds < 150) return;
            _last = DateTime.UtcNow;
            P?.Report(new DownloadProgress(Done, Total, File, Session / Math.Max(Sw.Elapsed.TotalSeconds, 0.5), Index, Count));
        }
    }

    public static async Task InstallAsync(ReleaseManifest m, string targetDir, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(targetDir);
        var root = Path.GetFullPath(targetDir);

        // Speicherplatz pruefen (Reserve 5 %)
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(root)!);
            // Schon vorhandene Dateien brauchen keinen weiteren Platz (den Inhalt prüft die Schleife unten)
            long needed = m.TotalSize - m.Files.Where(f => new FileInfo(SafeCombine(root, f.Path)) is { Exists: true } x && x.Length == f.Size).Sum(f => f.Size);
            if (drive.AvailableFreeSpace < (long)(needed * 1.05))
                throw new IOException(Loc.T("dl_err_space", drive.Name, needed / 1024.0 / 1024 / 1024));
        }
        catch (IOException) { throw; }
        catch (Exception ex) { Log.Write("Speicherplatzprüfung: " + ex.Message); }

        var t = new Tracker { Total = m.TotalSize, Count = m.Files.Count, P = progress };

        for (int i = 0; i < m.Files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var f = m.Files[i];
            var dest = SafeCombine(root, f.Path);
            t.File = f.Path; t.Index = i + 1; t.Report(true);

            // bereits korrekt vorhanden -> ueberspringen (Fortsetzen nach Abbruch)
            if (File.Exists(dest) && new FileInfo(dest).Length == f.Size && await HashAsync(dest, ct) == f.Sha256.ToUpperInvariant())
            {
                t.Done += f.Size; t.Report(true);
                continue;
            }

            var url = ResolveUrl(m, f);
            var doneBefore = t.Done;
            for (int attempt = 1; ; attempt++)
            {
                t.Done = doneBefore;   // jeder Versuch zählt den Teil-Download neu
                try { await DownloadFileAsync(f, url, dest, t, ct); break; }
                catch (Exception ex) when (ex is HttpRequestException or IOException && attempt < 3)
                {
                    Log.Write($"Download-Versuch {attempt} fehlgeschlagen ({f.Path}): {ex.Message}");
                    await Task.Delay(TimeSpan.FromSeconds(2 * attempt), ct);
                }
            }
        }

        var marker = new { version = m.Version, installedAtUtc = DateTime.UtcNow, files = m.Files.Count };
        File.WriteAllText(Path.Combine(root, GameValidator.InstallMarker), JsonSerializer.Serialize(marker, Json.Options));
        t.Report(true);
        Log.Write($"Installation abgeschlossen: Version {m.Version} in {root}");
    }

    private static async Task DownloadFileAsync(ManifestFile f, Uri url, string dest, Tracker t, CancellationToken ct)
    {
        var part = dest + ".part";
        ActivityLog.Net($"HTTPS: {url.Host} · {f.Path}");
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

        long existing = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (existing > f.Size) { File.Delete(part); existing = 0; }

        if (existing < f.Size)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (existing > 0) req.Headers.Range = new RangeHeaderValue(existing, null);
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

            if (resp.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            {
                File.Delete(part);
                throw new HttpRequestException("range request rejected; restarting");
            }
            resp.EnsureSuccessStatusCode();

            if (existing > 0 && resp.StatusCode != HttpStatusCode.PartialContent)
                existing = 0; // Server ignoriert Range -> komplett neu

            t.Done += existing; t.Report(true);

            await using var net = await resp.Content.ReadAsStreamAsync(ct);
            await using var fs = new FileStream(part, existing > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
            var buf = new byte[81920];
            int n;
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
            while (true)
            {
                // Pro Lesevorgang höchstens 60 s ohne Daten (wie beim Update); IOException = neuer Versuch
                stall.CancelAfter(TimeSpan.FromSeconds(60));
                try { n = await net.ReadAsync(buf, stall.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException(Loc.T("upd_err_stall")); }
                if (n <= 0) break;
                await fs.WriteAsync(buf.AsMemory(0, n), ct);
                t.Done += n; t.Session += n; t.Report();
            }
        }
        else t.Done += existing;

        if (new FileInfo(part).Length != f.Size || await HashAsync(part, ct) != f.Sha256.ToUpperInvariant())
        {
            t.Done -= Math.Min(t.Done, new FileInfo(part).Length);
            File.Delete(part);
            throw new InvalidDataException(Loc.T("dl_err_hash", f.Path));
        }
        File.Move(part, dest, true);
        t.Report(true);
    }

    private static async Task<string> HashAsync(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        return Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)); // Grossbuchstaben
    }
}
