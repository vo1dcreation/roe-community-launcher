using System.Windows;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

public partial class App : Application
{
    private Mutex? _single;
    private bool _owned;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Loc.Set(Loc.Detect(SettingsService.Load().Language));

        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Write("Unhandled: " + ex.Exception);
            Dlg.Show(Loc.T("app_error", ex.Exception.Message, AppPaths.LogFile),
                "RoE Community Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };

        // Fehler außerhalb des UI-Threads nur protokollieren (kein Absturz ohne Spur)
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Write("Unhandled (domain): " + ex.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Write("Unobserved task: " + ex.Exception); ex.SetObserved(); };

        // Nur eine Instanz: zwei Launcher könnten sonst gleichzeitig die Sprachchat-DLL tauschen.
        // Nach einem Update startet die neue Version, während die alte sich noch beendet: dann kurz warten.
        var updated = e.Args.Contains(UpdateInstaller.UpdatedArg);
        _single = new Mutex(false, @"Local\ROECommunityLauncher.SingleInstance");
        // Über Steam gestartet: Hat gerade der Launcher selbst Steam aufgerufen, gibt er die Sperre vorher frei und beendet sich; kurz warten.
        var fromSteam = e.Args.Contains(ROECommunityLauncher.MainWindow.SteamArg);
        try { _owned = _single.WaitOne(updated ? 20000 : fromSteam ? 2000 : 0); }
        catch (AbandonedMutexException) { _owned = true; }
        if (!_owned)
        {
            // Läuft schon: dem offenen Launcher Bescheid geben (nach vorn holen bzw. Start über Steam), statt eine Meldung zu zeigen.
            if (!InstanceSignal.Send(fromSteam ? InstanceSignal.SteamPlay : InstanceSignal.Activate))
                Dlg.Show(Loc.T("app_running"), "RoE Community Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        // Ladebildschirm, außer beim Start mit Windows (dann im Hintergrund in den Infobereich)
        if (e.Args.Contains(Autostart.TrayArg))
        {
            var quiet = new MainWindow();
            MainWindow = quiet;
            quiet.StartQuiet();
            return;
        }
        var splash = new SplashWindow();
        splash.ContentRendered += async (_, _) =>
        {
            var shownAt = DateTime.UtcNow;
            MainWindow main;
            try { main = new MainWindow(); }
            catch { splash.Close(); throw; }
            MainWindow = main;
            var rest = SplashWindow.MinDuration - (DateTime.UtcNow - shownAt);
            if (rest > TimeSpan.Zero) await Task.Delay(rest);
            main.Show();
            main.Activate();
            splash.Finish();
        };
        splash.Show();
    }

    /// <summary>Vor der Übergabe an Steam: Sperre freigeben, damit der von Steam gestartete Launcher sofort übernehmen kann.</summary>
    public void ReleaseSingleInstance()
    {
        try { if (_owned) { _single?.ReleaseMutex(); _owned = false; } } catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { if (_owned) _single?.ReleaseMutex(); } catch { }
        _single?.Dispose();
        base.OnExit(e);
    }
}

/// <summary>Benannte Signale zwischen zwei Launcher-Prozessen desselben Benutzers (nur innerhalb der Sitzung, ohne Daten).</summary>
public static class InstanceSignal
{
    public const string Activate = @"Local\ROECommunityLauncher.Activate";
    public const string SteamPlay = @"Local\ROECommunityLauncher.SteamPlay";

    public static bool Send(string name)
    {
        try { using var h = EventWaitHandle.OpenExisting(name); return h.Set(); }
        catch { return false; }
    }

    /// <summary>Wartet im Hintergrund auf das Signal und ruft dann <paramref name="onSignal"/> auf (Hintergrund-Thread).</summary>
    public static void Listen(string name, Action onSignal)
    {
        var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        new Thread(() => { while (true) { handle.WaitOne(); onSignal(); } }) { IsBackground = true, Name = "signal " + name }.Start();
    }
}
