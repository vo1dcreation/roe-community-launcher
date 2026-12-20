using System.Diagnostics;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher.Roe;

/// <summary>
/// Über Steams „Spielen“ gestartet, steckt das Steam-Overlay im Launcher und reicht sich an das Spiel weiter. Im Spiel fängt
/// es dann Enter ab, und der Chat öffnet sich nicht. Das Overlay geht nur eine Stufe weiter: Startet der Launcher das Spiel
/// über cmd.exe, kommt es nicht mehr im Spiel an (wie bei Barrufets Skript, das über cmd und PowerShell startet).
/// Die Spielzeit zählt Steam weiter über den Launcher.
/// </summary>
public static class SteamOverlay
{
    /// <summary>Ist das Overlay in diesem Prozess geladen?</summary>
    public static bool Active
    {
        get
        {
            try
            {
                foreach (ProcessModule m in Process.GetCurrentProcess().Modules)
                    if (m.ModuleName.StartsWith("gameoverlayrenderer", StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
            return false;
        }
    }

    /// <summary>Nur mit Pfaden und Argumenten, die cmd nicht anders deutet.</summary>
    public static bool CanHop(string client, string args) =>
        (client + args).IndexOfAny(new[] { '"', '&', '|', '<', '>', '^', '%', '!' }) < 0;

    /// <summary>Startet das Spiel über cmd.exe und gibt den Spielprozess zurück, sobald er läuft (höchstens 120 s).</summary>
    public static async Task<Process> StartWithoutAsync(string client, string args)
    {
        var exe = Path.Combine(client, RoePaths.ClientExe);
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        ActivityLog.Sys("Steam overlay found: game started through cmd.exe so the overlay does not catch Enter");
        var psi = new ProcessStartInfo(cmd, $"/d /c start \"\" /D \"{client}\" \"{exe}\" {args}")
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = client
        };
        using (var hop = Process.Start(psi) ?? throw new InvalidOperationException(Loc.T("dlg_play_failed")))
            await hop.WaitForExitAsync();
        var until = DateTime.UtcNow.AddSeconds(120);
        while (DateTime.UtcNow < until)
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(RoePaths.ClientExe)))
            {
                try { if (string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) return p; }
                // Zugriff auf den Pfad verweigert (z. B. Spiel mit Administratorrechten): Prozessname genügt
                catch (System.ComponentModel.Win32Exception) { return p; }
                catch { }
                p.Dispose();
            }
            await Task.Delay(250);
        }
        throw new InvalidOperationException(Loc.T("dlg_play_failed"));
    }
}
