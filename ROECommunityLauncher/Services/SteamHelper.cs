using System.Diagnostics;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Von Steam gestarteter Prozess (--steam): ohne Fenster, ohne Netz. Er bittet den offenen Launcher, das Spiel zu starten, und
/// wartet, bis es zu Ende ist. So lange zählt Steam die Spielzeit, und der Launcher selbst bleibt einfach offen.
/// Läuft noch kein Launcher, öffnet er ihn über den Explorer (als Kind dieses Prozesses würde Steam ihn weiter als Spiel zählen).
/// </summary>
public static class SteamHelper
{
    private const string HelperName = @"Local\ROECommunityLauncher.SteamHelper";
    /// <summary>Besteht, solange der Launcher einen Start über Steam bearbeitet. Endet er (auch durch Absturz), verschwindet es von selbst.</summary>
    private const string SessionName = @"Local\ROECommunityLauncher.SteamSession";

    public static bool Running
    {
        get
        {
            try
            {
                if (!Mutex.TryOpenExisting(HelperName, out var m)) return false;
                m.Dispose();
                return true;
            }
            catch { return false; }   // andere Rechte: wie nicht vorhanden behandeln
        }
    }

    public static IDisposable OpenSession() => new EventWaitHandle(false, EventResetMode.ManualReset, SessionName);

    public static bool SessionOpen()
    {
        if (!EventWaitHandle.TryOpenExisting(SessionName, out var h)) return false;
        h.Dispose();
        return true;
    }

    /// <summary>Nur nachsehen, nicht belegen: Sonst hielte ein gerade startender Launcher den Helfer für einen offenen Launcher.</summary>
    private static bool LauncherRunning()
    {
        if (!Mutex.TryOpenExisting(App.SingleInstanceName, out var m)) return false;
        m.Dispose();
        return true;
    }

    private static bool GameRunning()
    {
        var found = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(RoePaths.ClientExe));
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    }

    private static void StartLauncher()
    {
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        using var _ = Process.Start(new ProcessStartInfo(explorer)
            { ArgumentList = { Environment.ProcessPath ?? UpdateInstaller.ExePath }, UseShellExecute = false });
    }

    public static void Run()
    {
        try
        {
            using var only = new Mutex(false, HelperName, out var first);
            if (!first) { InstanceSignal.Send(InstanceSignal.Activate); return; }
            Log.Write("Steam-Helfer: " + Wait(LauncherRunning, StartLauncher, () => InstanceSignal.Send(InstanceSignal.SteamPlay), SessionOpen, GameRunning, Thread.Sleep));
        }
        catch (Exception ex) { Log.Write("Steam-Helfer: " + ex); }
    }

    /// <summary>Ablauf ohne Windows-Abhängigkeiten (testbar); gibt für das Protokoll zurück, warum er endet.</summary>
    internal static string Wait(Func<bool> launcherRunning, Action startLauncher, Func<bool> sendPlay, Func<bool> sessionOpen, Func<bool> gameRunning, Action<int> sleep)
    {
        if (!launcherRunning()) startLauncher();
        // Der Launcher hört erst zu, wenn sein Fenster steht. Läuft 30 s lang keiner, gibt der Helfer auf.
        for (var missing = 0; !sendPlay(); sleep(500))
        {
            missing = launcherRunning() ? 0 : missing + 1;
            if (missing >= 60) return "kein Launcher";
        }
        for (var i = 0; !sessionOpen(); i++)
        {
            if (i >= 60) return "Start nicht angenommen";
            sleep(500);
        }
        while (sessionOpen()) sleep(500);
        // Launcher während des Spiels beendet: Die Spielzeit läuft bis zum Spielende weiter
        while (gameRunning()) sleep(2000);
        return "fertig";
    }
}
