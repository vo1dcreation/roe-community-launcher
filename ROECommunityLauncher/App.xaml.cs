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
                "ROE Community Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };

        // Fehler außerhalb des UI-Threads nur protokollieren (kein Absturz ohne Spur)
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Write("Unhandled (domain): " + ex.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Write("Unobserved task: " + ex.Exception); ex.SetObserved(); };

        // Nur eine Instanz: zwei Launcher könnten sonst gleichzeitig die Sprachchat-DLL tauschen.
        // Nach einem Update startet die neue Version, während die alte sich noch beendet: dann kurz warten.
        var updated = e.Args.Contains(UpdateInstaller.UpdatedArg);
        _single = new Mutex(false, @"Local\ROECommunityLauncher.SingleInstance");
        try { _owned = _single.WaitOne(updated ? 20000 : 0); }
        catch (AbandonedMutexException) { _owned = true; }
        if (!_owned)
        {
            Dlg.Show(Loc.T("app_running"), "ROE Community Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var main = new MainWindow();
        MainWindow = main;
        main.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { if (_owned) _single?.ReleaseMutex(); } catch { }
        _single?.Dispose();
        base.OnExit(e);
    }
}
