using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Update per Klick: Paket aus den GitHub-Releases dieses Projekts laden, gegen SHA256SUMS.txt prüfen,
/// entpacken, Programmdateien austauschen und neu starten. Nichts davon ohne Bestätigung des Spielers.
/// Ab 0.27.1 tauscht nicht die laufende Version ihre eigenen Dateien aus (Umbenennen der laufenden exe wirkt auf
/// Virenscanner wie Schadsoftware), sondern die bereits geprüfte neue Version: Sie startet aus dem Entpack-Ordner,
/// wartet, bis die alte beendet ist, kopiert sich in den Programmordner und startet dort neu.
/// Bei einem Fehler wird der vorherige Stand wiederhergestellt.
/// </summary>
public static class UpdateInstaller
{
    private const long MaxZipBytes = 600L * 1024 * 1024, MaxUnpackedBytes = 2L * 1024 * 1024 * 1024;
    public const string UpdatedArg = "--updated";
    /// <summary>Interner Aufruf der neuen Version aus dem Entpack-Ordner: --apply-update &lt;pid&gt; &lt;Programmordner&gt;</summary>
    public const string ApplyArg = "--apply-update";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient(NetHandler.Create()) { Timeout = TimeSpan.FromMinutes(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"ROECommunityLauncher/{UpdateService.Current.ToString(3)}");
        return c;
    }

    public static string AppDir => Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    public static string ExePath => Path.Combine(AppDir, "ROECommunityLauncher.exe");
    /// <summary>Vom Update umbenannte Dateien (relativ zum Programmordner), die beim nächsten Start gelöscht werden.</summary>
    private static string OldListFile => Path.Combine(AppPaths.ConfigDir, "update-old-files.txt");
    /// <summary>Arbeitsordner im Programmordner (nicht in AppData): Laden, Prüfen, Entpacken, Sicherung beim Austausch.</summary>
    private static string WorkRoot => Path.Combine(AppDir, "_update");
    /// <summary>Arbeitsordner bis 0.27.0, wird nur noch aufgeräumt.</summary>
    private static string LegacyWorkRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ROECommunityLauncher", "update");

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
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
            while (true)
            {
                // Pro Lesevorgang höchstens 60 s ohne Daten, sonst hängt das Update bei abgerissener Verbindung
                stall.CancelAfter(TimeSpan.FromSeconds(60));
                try { n = await net.ReadAsync(buf, stall.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new UpdateFailed(Loc.T("upd_err_stall")); }
                if (n <= 0) break;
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
    /// Übergibt an die neue, bereits geprüfte Version im Entpack-Ordner. Sie wartet, bis dieser Prozess beendet ist,
    /// und tauscht dann die Dateien aus. Danach muss sich die laufende Version beenden.
    /// </summary>
    public static void StartApply(string staging)
    {
        var exe = Path.Combine(staging, "ROECommunityLauncher.exe");
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = staging };
        psi.ArgumentList.Add(ApplyArg);
        psi.ArgumentList.Add(Environment.ProcessId.ToString());
        psi.ArgumentList.Add(AppDir.TrimEnd(Path.DirectorySeparatorChar));
        ActivityLog.Sys($"update: start {exe} {ApplyArg}");
        Process.Start(psi);
    }

    /// <summary>
    /// Läuft in der neuen Version aus dem Entpack-Ordner (&lt;Programmordner&gt;\_update\&lt;Version&gt;\new\).
    /// Kopiert die eigenen Dateien in den Programmordner (Originale vorher gesichert) und startet dort neu.
    /// Bei einem Fehler wird der vorherige Stand zurückkopiert und die bisherige Version gestartet.
    /// </summary>
    public static void RunApply(string[] args)
    {
        var sep = Path.DirectorySeparatorChar;
        string target;
        int pid;
        try
        {
            var i = Array.IndexOf(args, ApplyArg);
            pid = int.Parse(args[i + 1]);
            target = Path.GetFullPath(args[i + 2]).TrimEnd(sep) + sep;
        }
        catch (Exception ex) { Log.Write("update apply: bad arguments " + ex.Message); return; }

        var staging = AppDir;   // eigener Ordner = geprüfte neue Version
        var work = Path.GetFullPath(Path.Combine(staging, "..")).TrimEnd(sep) + sep;
        // Nur aus dem eigenen Arbeitsordner eines Launcher-Programmordners heraus
        if (!staging.StartsWith(Path.Combine(target, "_update") + sep, StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(target, "ROECommunityLauncher.exe")))
        {
            Log.Write($"update apply: refused ({staging} → {target})");
            return;
        }

        try { using var p = Process.GetProcessById(pid); p.WaitForExit(60000); } catch { /* schon beendet */ }
        Thread.Sleep(300);

        var backupDir = Path.Combine(work, "backup");
        var files = Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(staging, f)).ToList();
        var placed = new List<(string Target, string? Backup)>();
        try
        {
            foreach (var rel in files)
            {
                var dest = Path.GetFullPath(Path.Combine(target, rel));
                if (!dest.StartsWith(target, StringComparison.OrdinalIgnoreCase)) throw new UpdateFailed("path outside the program folder: " + rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                string? backup = null;
                if (File.Exists(dest))
                {
                    backup = Path.Combine(backupDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    Retry(() => File.Copy(dest, backup, true));
                }
                placed.Add((dest, backup));
                Retry(() => File.Copy(Path.Combine(staging, rel), dest, true));
            }
            ActivityLog.Disk($"update: {placed.Count} files copied to {target}");
            Process.Start(new ProcessStartInfo(Path.Combine(target, "ROECommunityLauncher.exe"), UpdatedArg) { UseShellExecute = false, WorkingDirectory = target });
        }
        catch (Exception ex)
        {
            Log.Write("update apply: " + ex);
            foreach (var (dest, backup) in placed)
            {
                try { if (backup != null) Retry(() => File.Copy(backup, dest, true)); else File.Delete(dest); } catch { }
            }
            try { Process.Start(new ProcessStartInfo(Path.Combine(target, "ROECommunityLauncher.exe")) { UseShellExecute = false, WorkingDirectory = target }); }
            catch (Exception ex2) { Log.Write("update apply restart: " + ex2.Message); }
        }
    }

    /// <summary>Dateien können kurz gesperrt sein (Virenscanner, Windows Explorer): ein paar Mal erneut versuchen.</summary>
    private static void Retry(Action a)
    {
        for (var n = 1; ; n++)
        {
            try { a(); return; }
            catch (IOException) when (n < 20) { Thread.Sleep(250); }
            catch (UnauthorizedAccessException) when (n < 20) { Thread.Sleep(250); }
        }
    }

    /// <summary>
    /// Beim Start: Reste eines Updates entfernen. Gelöscht werden nur *.old-Dateien, die ein Update selbst umbenannt hat,
    /// nie beliebige *.old-Dateien im Ordner (der Launcher kann z. B. direkt im Ordner „Downloads“ liegen).
    /// </summary>
    public static void Cleanup()
    {
        try
        {
            var pending = new List<string>();
            if (File.Exists(OldListFile))
                pending.AddRange(File.ReadAllLines(OldListFile).Select(l => l.Trim()).Where(l => l != ""));
            // Liegengebliebene Reste älterer Updates (bis 0.27.0 wurde umbenannt) immer mit aufräumen,
            // aber nur Dateien des Launchers selbst (siehe LegacyOldFiles)
            pending.AddRange(LegacyOldFiles());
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
        // Arbeitsordner entfernen; die Hilfsinstanz aus dem Entpack-Ordner beendet sich evtl. gerade noch
        foreach (var root in new[] { WorkRoot, LegacyWorkRoot })
            for (var n = 0; n < 10 && Directory.Exists(root); n++)
            {
                try { Directory.Delete(root, true); }
                catch { Thread.Sleep(1000); }
            }
        RemoveOldLayout();
        RemoveOldRuntimes();
    }

    /// <summary>
    /// Reste von Updates bis 0.27.0 (Umbenennen zu *.old). Nur *.old-Dateien neben einer gleichnamigen Datei, und nur
    /// in den Bereichen, die das Paket selbst enthält: Config\, runtime\, tools\ und in der obersten Ebene nur Dateien
    /// des Launchers (ROECommunityLauncher.*, LICENSE.txt). Fremde *.old-Dateien (z. B. im Ordner „Downloads“) bleiben.
    /// </summary>
    private static IEnumerable<string> LegacyOldFiles()
    {
        IEnumerable<string> Scan(string dir, SearchOption opt) =>
            Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*.old", opt) : Enumerable.Empty<string>();
        static bool Own(string f)
        {
            var n = Path.GetFileName(f);
            return n.StartsWith("ROECommunityLauncher.", StringComparison.OrdinalIgnoreCase)
                || n.Equals("LICENSE.txt.old", StringComparison.OrdinalIgnoreCase);
        }
        var candidates = Scan(AppDir, SearchOption.TopDirectoryOnly).Where(Own)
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
            // Nur bekannte Namen löschen: was die Laufzeit in runtime\ ebenfalls enthält, und Dateien des Launchers
            var runtimeFiles = new HashSet<string>(
                Directory.EnumerateFiles(runtimeDir, "*", SearchOption.AllDirectories).Select(x => Path.GetFileName(x)),
                StringComparer.OrdinalIgnoreCase);
            bool Known(string name) => runtimeFiles.Contains(name)
                || name.StartsWith("ROECommunityLauncher.", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("mscordaccore_", StringComparison.OrdinalIgnoreCase);   // Name enthält die Laufzeitversion

            int removed = 0;
            void Remove(string f) { try { File.Delete(f); removed++; } catch { try { File.Move(f, f + ".old", true); } catch { } } }

            foreach (var f in Directory.EnumerateFiles(AppDir, "*", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(f);
                if (keep.Contains(name)) continue;
                if (((name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)) && Known(name))
                    || name.Equals("createdump.exe", StringComparison.OrdinalIgnoreCase))
                    Remove(f);
            }
            // Sprachordner der alten Laufzeit (cs, de, zh-Hans …): nur Ordner, die ausschließlich bekannte *.resources.dll enthalten
            foreach (var d in Directory.EnumerateDirectories(AppDir))
            {
                var dn = Path.GetFileName(d);
                if (new[] { "Config", "tools", "runtime" }.Any(k => dn.Equals(k, StringComparison.OrdinalIgnoreCase))) continue;
                var files = Directory.GetFiles(d, "*", SearchOption.AllDirectories);
                if (files.Length == 0 || !files.All(x => x.EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase) && Known(Path.GetFileName(x)))) continue;
                foreach (var f in files) Remove(f);
                try { Directory.Delete(d, true); } catch { }
            }
            ActivityLog.Disk($"cleanup: {removed} files of the previous program layout removed from {AppDir}");
        }
        catch (Exception ex) { Log.Write("cleanup old layout: " + ex.Message); }
    }
}
