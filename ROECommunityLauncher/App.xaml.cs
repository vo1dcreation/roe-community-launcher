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
        // UI-Testmodus (CI): zuerst auswerten, damit nichts davon die echten Benutzerdaten oder das Netz berührt
        if (e.Args.Contains(UiTestMode.Arg))
        {
            if (!UiTestMode.TryParse(e.Args))
            {
                Console.Error.WriteLine(UiTestMode.Error);
                Shutdown(2);
                return;
            }
            StartUiTest();
            return;
        }
        // Interner Schritt eines Updates: neue Version kopiert sich in den Programmordner, ohne Fenster
        if (e.Args.Contains(UpdateInstaller.ApplyArg))
        {
            UpdateInstaller.RunApply(e.Args);
            Shutdown();
            return;
        }
        Loc.Set(Loc.Detect(SettingsService.Load().Language));

        // Direkt aus dem ZIP/RAR gestartet (Windows/WinRAR/7-Zip entpacken dann nur Teile in einen Temp-Ordner):
        // Es fehlen Dateien der Laufzeit, der Launcher stürzt später ab. Gleich sagen, was zu tun ist.
        if (RunsFromArchive())
        {
            Log.Write("Start aus einem Archiv/Temp-Ordner: " + AppContext.BaseDirectory);
            Dlg.Show(Loc.T("app_from_archive"), "RoE Community Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown();
            return;
        }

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
            MainWindow quiet;
            try
            {
                quiet = new MainWindow();
                MainWindow = quiet;
                quiet.StartQuiet();
            }
            catch (Exception ex)
            {
                // Sonst bliebe ein unsichtbarer Prozess mit der Einzelinstanz-Sperre zurück
                Log.Write("Start mit Windows fehlgeschlagen: " + ex);
                Shutdown();
                return;
            }
            if (SettingsService.Load().AutostartOpen) _ = OpenAfterBootAsync(quiet);
            return;
        }
        var splash = new SplashWindow();
        splash.ContentRendered += async (_, _) =>
        {
            var shownAt = DateTime.UtcNow;
            MainWindow main;
            try { main = new MainWindow(); }
            catch { splash.Close(); Shutdown(); throw; }
            MainWindow = main;
            var rest = SplashWindow.MinDuration - (DateTime.UtcNow - shownAt);
            if (rest > TimeSpan.Zero) await Task.Delay(rest);
            main.Show();
            main.Activate();
            splash.Finish();
        };
        splash.Show();
    }

    /// <summary>
    /// Start im UI-Testmodus: Beispieldaten nach &lt;out&gt;/appdata schreiben, Sprache setzen, Hauptfenster direkt zeigen.
    /// Ohne Einzelinstanz-Sperre, Ladebildschirm, Einrichtung, Infobereich und Update-Prüfung; Fehler gehen nur ins Testprotokoll,
    /// damit kein Dialog den Testlauf blockiert.
    /// </summary>
    private void StartUiTest()
    {
        DispatcherUnhandledException += (_, ex) => { UiTestMode.Log("Unhandled: " + ex.Exception); ex.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => UiTestMode.Log("Unhandled (domain): " + ex.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, ex) => { UiTestMode.Log("Unobserved task: " + ex.Exception); ex.SetObserved(); };
        UiTestMode.Prepare();
        Loc.Set(UiTestMode.Lang);
        var main = new MainWindow();
        MainWindow = main;
        main.Show();
        main.Activate();
        UiTestMode.Log("MainWindow shown");
    }

    /// <summary>
    /// Start mit Windows: warten, bis Windows fertig ist (Symbol im Infobereich da, Rechner mindestens 40 s an), dann
    /// Ladebildschirm abspielen und das Fenster öffnen. Zu früh angelegt bliebe es sonst schwarz.
    /// </summary>
    private static async Task OpenAfterBootAsync(MainWindow main)
    {
        for (var i = 0; i < 24 && !main.TrayReady; i++) await Task.Delay(2500);
        var rest = TimeSpan.FromSeconds(40) - TimeSpan.FromMilliseconds(Environment.TickCount64);
        if (rest > TimeSpan.Zero) await Task.Delay(rest);
        await Task.Delay(3000);
        if (main.IsVisible && main.WindowState != WindowState.Minimized) return;   // schon selbst geöffnet

        Log.Write("Start mit Windows: Ladebildschirm und Fenster öffnen");
        var opened = false;
        void Open() { if (opened) return; opened = true; main.OpenFromBoot(); }
        var splash = new SplashWindow();
        splash.ContentRendered += async (_, _) =>
        {
            await Task.Delay(SplashWindow.MinDuration);
            Open();
            splash.Finish();
        };
        splash.Show();
        // Falls der Ladebildschirm nicht zeichnet: Fenster trotzdem öffnen
        await Task.Delay(SplashWindow.MinDuration + TimeSpan.FromSeconds(4));
        if (!opened) { Open(); try { splash.Close(); } catch { } }
    }

    private static bool RunsFromArchive()
    {
        try
        {
            var dir = Path.GetFullPath(AppContext.BaseDirectory);
            var temp = Path.GetFullPath(Path.GetTempPath());
            if (!dir.StartsWith(temp, StringComparison.OrdinalIgnoreCase)) return false;
            var rest = dir[temp.Length..];
            return rest.Contains("Rar$", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("7z", StringComparison.OrdinalIgnoreCase)
                || rest.Contains(".zip", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("Temp1_", StringComparison.OrdinalIgnoreCase)
                || !File.Exists(Path.Combine(dir, "runtime", "shared", "Microsoft.WindowsDesktop.App", Environment.Version.ToString(3), "Accessibility.dll"))
                   && Directory.Exists(Path.Combine(dir, "runtime"));
        }
        catch { return false; }
    }

    /// <summary>Vor der Übergabe an Steam: Sperre freigeben, damit der von Steam gestartete Launcher sofort übernehmen kann.</summary>
    public void ReleaseSingleInstance()
    {
        try { if (_owned) { _single?.ReleaseMutex(); _owned = false; } } catch { }
    }

    /// <summary>Die Übergabe an Steam ist fehlgeschlagen: Sperre wieder nehmen (auf dem UI-Thread, wie beim Start).</summary>
    public void ReacquireSingleInstance()
    {
        try { if (!_owned && _single != null) _owned = _single.WaitOne(0); }
        catch (AbandonedMutexException) { _owned = true; }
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
        if (UiTestMode.Active) return;   // Testmodus: nicht mit anderen Launcher-Prozessen sprechen
        var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        new Thread(() => { while (true) { handle.WaitOne(); onSignal(); } }) { IsBackground = true, Name = "signal " + name }.Start();
    }
}
