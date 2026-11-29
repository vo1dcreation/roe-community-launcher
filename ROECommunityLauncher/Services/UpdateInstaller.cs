using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Update per Klick: Paket aus den GitHub-Releases dieses Projekts laden, gegen SHA256SUMS.txt prüfen,
/// entpacken, Programmdateien austauschen (alte als *.old) und neu starten. Nichts davon ohne Bestätigung des Spielers.
/// Bei einem Fehler bleibt die bisherige Version unverändert.
/// </summary>
public static class UpdateInstaller
{
    private const long MaxZipBytes = 600L * 1024 * 1024, MaxUnpackedBytes = 2L * 1024 * 1024 * 1024;
    public const string UpdatedArg = "--updated";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true }) { Timeout = TimeSpan.FromMinutes(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"ROECommunityLauncher/{UpdateService.Current.ToString(3)}");
        return c;
    }

    public static string AppDir => Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    public static string ExePath => Path.Combine(AppDir, "ROECommunityLauncher.exe");
    /// <summary>Vom Update umbenannte Dateien (relativ zum Programmordner), die beim nächsten Start gelöscht werden.</summary>
    private static string OldListFile => Path.Combine(AppPaths.ConfigDir, "update-old-files.txt");
    private static string WorkRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ROECommunityLauncher", "update");

    public sealed class UpdateFailed : Exception { public UpdateFailed(string m, Exception? inner = null) : base(m, inner) { } }

    /// <summary>Lädt, prüft und entpackt das Paket. Ergebnis: Ordner mit der neuen Version.</summary>
    public static async Task<string> PrepareAsync(UpdateInfo u, IProgress<(string Stage, int Percent)> progress, CancellationToken ct)
    {
        if (!u.CanInstall) throw new UpdateFailed(Loc.T("upd_err_noasset"));
        if (!CanWriteAppDir()) throw new UpdateFailed(Loc.T("upd_err_folder"));

        var work = Path.Combine(WorkRoot, u.Latest.ToString(3));
        try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
        Directory.CreateDirectory(work);

        // 1) Prüfsummen (klein) und ihre Signatur: ohne gültige Signatur des Herausgebers wird nichts weiter geladen.
        ActivityLog.Net($"HTTPS github.com · {Path.GetFileName(u.SumsUrl)} (update {u.Latest.ToString(3)})");
        var sumsBytes = await GetSmallAsync(u.SumsUrl, ct);
        if (UpdateService.ReleaseKey != "")
        {
            ActivityLog.Net($"HTTPS github.com · {Path.GetFileName(u.SigUrl)}");
            var sig = System.Text.Encoding.ASCII.GetString(await GetSmallAsync(u.SigUrl, ct)).Trim();
            if (!ManifestVerifier.Verify(sumsBytes, sig, UpdateService.ReleaseKey))
            {
                ActivityLog.Disk($"update {u.Latest.ToString(3)}: signature invalid");
                throw new UpdateFailed(Loc.T("upd_err_sig"));
            }
            ActivityLog.Disk($"update {u.Latest.ToString(3)}: signature ok");
        }
        var sums = System.Text.Encoding.UTF8.GetString(sumsBytes);
        var expected = sums.Split('\n')
            .Select(l => Regex.Match(l.Trim(), @"^([0-9a-fA-F]{64})\s+\*?(.+)$"))
            .Where(m => m.Success && m.Groups[2].Value.Trim() == u.ZipName)
            .Select(m => m.Groups[1].Value.ToLowerInvariant()).FirstOrDefault()
            ?? throw new UpdateFailed(Loc.T("upd_err_noasset"));

        // 2) Paket mit Fortschritt laden
        var zip = Path.Combine(work, u.ZipName);
        ActivityLog.Net($"HTTPS github.com · {u.ZipName}");
        using (var r = await Http.GetAsync(u.ZipUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            r.EnsureSuccessStatusCode();
            var total = r.Content.Headers.ContentLength ?? (u.ZipSize > 0 ? u.ZipSize : 0);
            if (total > MaxZipBytes) throw new UpdateFailed(Loc.T("upd_err_package"));
            await using var net = await r.Content.ReadAsStreamAsync(ct);
            await using var fs = new FileStream(zip, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
            var buf = new byte[81920]; long done = 0; int n, last = -1;
            while ((n = await net.ReadAsync(buf, ct)) > 0)
            {
                done += n;
                if (done > MaxZipBytes) throw new UpdateFailed(Loc.T("upd_err_package"));
                await fs.WriteAsync(buf.AsMemory(0, n), ct);
                var pct = total > 0 ? (int)(done * 100 / total) : 0;
                if (pct != last) { last = pct; progress.Report((Loc.T("upd_downloading", pct), pct)); }
            }
        }

        // 3) Prüfsumme
        progress.Report((Loc.T("upd_verifying"), 100));
        string actual;
        await using (var fs = File.OpenRead(zip)) actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)).ToLowerInvariant();
        if (actual != expected) { ActivityLog.Disk($"update {u.Latest.ToString(3)}: checksum mismatch"); throw new UpdateFailed(Loc.T("upd_err_hash")); }
        ActivityLog.Disk($"update {u.Latest.ToString(3)}: checksum ok ({actual[..12]}…)");

        // 4) Entpacken (ohne Pfad-Ausbrüche, mit Größenlimit)
        progress.Report((Loc.T("upd_installing"), 100));
        var staging = Path.Combine(work, "new") + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(staging);
        await Task.Run(() =>
        {
            using var archive = ZipFile.OpenRead(zip);
            long sum = 0;
            foreach (var e in archive.Entries)
            {
                var target = Path.GetFullPath(Path.Combine(staging, e.FullName));
                if (!target.StartsWith(staging, StringComparison.OrdinalIgnoreCase)) throw new UpdateFailed(Loc.T("upd_err_package"));
                if (e.FullName.EndsWith('/') || e.FullName.EndsWith('\\')) { Directory.CreateDirectory(target); continue; }
                sum += e.Length;
                if (sum > MaxUnpackedBytes) throw new UpdateFailed(Loc.T("upd_err_package"));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                e.ExtractToFile(target, true);
            }
        }, ct);
        if (!File.Exists(Path.Combine(staging, "ROECommunityLauncher.exe"))) throw new UpdateFailed(Loc.T("upd_err_package"));
        return staging;
    }

    private static async Task<byte[]> GetSmallAsync(string url, CancellationToken ct)
    {
        if (url == "") throw new UpdateFailed(Loc.T("upd_err_noasset"));
        using var r = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        r.EnsureSuccessStatusCode();
        if (r.Content.Headers.ContentLength > 64 * 1024) throw new UpdateFailed(Loc.T("upd_err_package"));
        var bytes = await r.Content.ReadAsByteArrayAsync(ct);
        if (bytes.Length > 64 * 1024) throw new UpdateFailed(Loc.T("upd_err_package"));
        return bytes;
    }

    private static bool CanWriteAppDir()
    {
        try
        {
            var probe = Path.Combine(AppDir, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// Tauscht die Programmdateien aus: vorhandene werden zu *.old umbenannt (unter Windows auch bei laufenden Dateien möglich),
    /// die neuen an ihre Stelle verschoben. Bei einem Fehler wird alles zurückgerollt.
    /// </summary>
    public static void Apply(string staging)
    {
        var files = Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(staging, f)).ToList();
        var backups = new List<string>();   // Ziele, deren Original jetzt *.old heißt
        var placed = new List<string>();    // neu eingesetzte Dateien
        try
        {
            foreach (var rel in files)
            {
                var target = Path.GetFullPath(Path.Combine(AppDir, rel));
                if (!target.StartsWith(AppDir, StringComparison.OrdinalIgnoreCase)) throw new UpdateFailed(Loc.T("upd_err_package"));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (File.Exists(target))
                {
                    File.Move(target, target + ".old", true);
                    backups.Add(target);
                }
                File.Move(Path.Combine(staging, rel), target, true);
                placed.Add(target);
            }
            ActivityLog.Disk($"update: {placed.Count} files replaced in {AppDir}");
            // Beim nächsten Start nur genau diese *.old entfernen (nicht alle *.old im Ordner)
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(OldListFile)!);
                File.AppendAllLines(OldListFile, backups.Select(t => Path.GetRelativePath(AppDir, t) + ".old"));
            }
            catch (Exception ex) { Log.Write("update old list: " + ex.Message); }
        }
        catch (Exception ex)
        {
            foreach (var t in placed) { try { if (!backups.Contains(t)) File.Delete(t); } catch { } }
            foreach (var t in backups) { try { File.Move(t + ".old", t, true); } catch { } }
            Log.Write("update apply: " + ex);
            throw ex as UpdateFailed ?? new UpdateFailed(ex.Message, ex);
        }
    }

    /// <summary>Neue Version starten; die laufende beendet sich danach.</summary>
    public static void Restart()
    {
        ActivityLog.Sys($"restart {ExePath} {UpdatedArg}");
        Process.Start(new ProcessStartInfo(ExePath, UpdatedArg) { UseShellExecute = false, WorkingDirectory = AppDir });
    }

    /// <summary>
    /// Beim Start: Reste eines Updates entfernen. Gelöscht werden nur *.old-Dateien, die ein Update selbst umbenannt hat,
    /// nie beliebige *.old-Dateien im Ordner (der Launcher kann z. B. direkt im Ordner „Downloads“ liegen).
    /// </summary>
    public static void Cleanup(bool afterUpdate = false)
    {
        try
        {
            var pending = new List<string>();
            if (File.Exists(OldListFile))
                pending.AddRange(File.ReadAllLines(OldListFile).Select(l => l.Trim()).Where(l => l != ""));
            else if (afterUpdate)
                pending.AddRange(LegacyOldFiles());   // Update durch eine ältere Version (ohne Liste)
            var left = new List<string>();
            foreach (var rel in pending.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var f = Path.GetFullPath(Path.Combine(AppDir, rel));
                if (!f.StartsWith(AppDir, StringComparison.OrdinalIgnoreCase) || !f.EndsWith(".old", StringComparison.OrdinalIgnoreCase)) continue;
                try { if (File.Exists(f)) File.Delete(f); }
                catch { left.Add(rel); /* noch in Benutzung: beim nächsten Start */ }
            }
            if (left.Count > 0) File.WriteAllLines(OldListFile, left);
            else if (File.Exists(OldListFile)) File.Delete(OldListFile);
        }
        catch (Exception ex) { Log.Write("cleanup: " + ex.Message); }
        try { if (Directory.Exists(WorkRoot)) Directory.Delete(WorkRoot, true); } catch { }
        RemoveOldLayout();
        RemoveOldRuntimes();
    }

    /// <summary>
    /// Updates durch Launcher bis 0.16 führen keine Liste. Dann nur *.old-Dateien neben einer gleichnamigen Datei,
    /// und nur in den Bereichen, die das Paket selbst enthält (oberste Ebene, Config\, runtime\, tools\).
    /// </summary>
    private static IEnumerable<string> LegacyOldFiles()
    {
        IEnumerable<string> Scan(string dir, SearchOption opt) =>
            Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*.old", opt) : Enumerable.Empty<string>();
        var candidates = Scan(AppDir, SearchOption.TopDirectoryOnly)
            .Concat(new[] { "Config", "runtime", "tools" }.SelectMany(d => Scan(Path.Combine(AppDir, d), SearchOption.AllDirectories)));
        foreach (var f in candidates)
            if (File.Exists(f[..^4])) yield return Path.GetRelativePath(AppDir, f);
    }

    /// <summary>
    /// Jedes Update mit neuer .NET-Version bringt unter runtime\ einen neuen Versionsordner mit; der alte wird nicht mehr benutzt.
    /// Entfernt werden nur Versionsordner, die nicht zur gerade laufenden Laufzeit gehören.
    /// </summary>
    private static void RemoveOldRuntimes()
    {
        try
        {
            var runtimeDir = Path.Combine(AppDir, "runtime") + Path.DirectorySeparatorChar;
            var core = Path.GetDirectoryName(Path.GetFullPath(typeof(object).Assembly.Location)) ?? "";
            if (!core.StartsWith(runtimeDir, StringComparison.OrdinalIgnoreCase)) return;   // läuft nicht aus runtime\
            var current = Path.GetFileName(core);
            if (!Regex.IsMatch(current, @"^\d+\.\d+\.\d+")) return;
            int removed = 0;
            foreach (var parent in new[] { @"shared\Microsoft.NETCore.App", @"shared\Microsoft.WindowsDesktop.App", @"host\fxr" })
            {
                var dir = Path.Combine(runtimeDir, parent);
                if (!Directory.Exists(dir) || !Directory.Exists(Path.Combine(dir, current))) continue;   // aktuelle Version muss da sein
                foreach (var d in Directory.EnumerateDirectories(dir))
                {
                    var name = Path.GetFileName(d);
                    if (name.Equals(current, StringComparison.OrdinalIgnoreCase) || !Regex.IsMatch(name, @"^\d+\.\d+\.\d+")) continue;
                    try { Directory.Delete(d, true); removed++; } catch { /* noch in Benutzung: beim nächsten Start */ }
                }
            }
            if (removed > 0) ActivityLog.Disk($"cleanup: {removed} unused .NET runtime folders removed (current {current})");
        }
        catch (Exception ex) { Log.Write("cleanup runtimes: " + ex.Message); }
    }

    /// <summary>
    /// Ab 0.9.1 liegt die .NET-Laufzeit im Unterordner runtime\. Wer per Klick von 0.8 (Laufzeit-DLLs direkt im Programmordner)
    /// oder vom fehlerhaften 0.9.0 aktualisiert hat, hat in der obersten Ebene noch die alten, jetzt unbenutzten Laufzeitdateien.
    /// Diese werden hier einmalig entfernt. Programmdateien des Launchers, Config\, runtime\ und tools\ bleiben unberührt.
    /// </summary>
    private static void RemoveOldLayout()
    {
        try
        {
            // Nur wenn die Laufzeit wirklich aus runtime\ kommt und alte Laufzeitdateien danebenliegen.
            var runtimeDir = Path.Combine(AppDir, "runtime") + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(typeof(object).Assembly.Location).StartsWith(runtimeDir, StringComparison.OrdinalIgnoreCase)) return;
            if (!File.Exists(Path.Combine(AppDir, "coreclr.dll")) && !File.Exists(Path.Combine(AppDir, "hostfxr.dll"))) return;

            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "ROECommunityLauncher.exe", "ROECommunityLauncher.dll",
                "ROECommunityLauncher.deps.json", "ROECommunityLauncher.runtimeconfig.json"
            };
            int removed = 0;
            void Remove(string f) { try { File.Delete(f); removed++; } catch { try { File.Move(f, f + ".old", true); } catch { } } }

            foreach (var f in Directory.EnumerateFiles(AppDir, "*", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(f);
                if (keep.Contains(name)) continue;
                if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("createdump.exe", StringComparison.OrdinalIgnoreCase))
                    Remove(f);
            }
            // Sprachordner der alten Laufzeit (cs, de, zh-Hans …): nur Ordner, die ausschließlich *.resources.dll enthalten
            foreach (var d in Directory.EnumerateDirectories(AppDir))
            {
                var dn = Path.GetFileName(d);
                if (new[] { "Config", "tools", "runtime" }.Any(k => dn.Equals(k, StringComparison.OrdinalIgnoreCase))) continue;
                var files = Directory.GetFiles(d, "*", SearchOption.AllDirectories);
                if (files.Length == 0 || !files.All(x => x.EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase))) continue;
                foreach (var f in files) Remove(f);
                try { Directory.Delete(d, true); } catch { }
            }
            ActivityLog.Disk($"cleanup: {removed} files of the previous program layout removed from {AppDir}");
        }
        catch (Exception ex) { Log.Write("cleanup old layout: " + ex.Message); }
    }
}
