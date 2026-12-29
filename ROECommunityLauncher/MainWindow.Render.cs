using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Schutz gegen ein schwarzes Fenster.
/// Beim Start mit Windows wurde das Fenster früher sofort angelegt; direkt nach dem Hochfahren schafft WPF dabei manchmal
/// den ersten Zeichendurchlauf nie (Fenster bleibt schwarz, Knöpfe reagieren nicht, „Loaded“ kommt nie).
/// Jetzt: Beim Autostart wird nur das Fensterhandle vorbereitet und alles im Hintergrund gestartet; gezeichnet wird erst
/// beim Öffnen. Ein Wächter prüft nach dem Öffnen, ob das Fenster fertig wird, legt sonst die Grafik neu an und
/// startet als letzte Möglichkeit den Launcher neu. Nach Ruhezustand, Entsperren oder Bildschirmwechsel wird die
/// Grafikausgabe ebenfalls frisch angelegt.
/// </summary>
public partial class MainWindow
{
    private readonly List<Action> _ready = new();
    private bool _readyDone, _renderPending, _watching;

    /// <summary>Statt „Loaded“: läuft einmal, sobald der Launcher bereit ist, auch wenn das Fenster noch nicht angezeigt wird.</summary>
    private void OnReady(Action a) => _ready.Add(a);

    private void RunReady()
    {
        if (_readyDone) return;
        _readyDone = true;
        foreach (var a in _ready)
            try { a(); } catch (Exception ex) { Log.Write("ready: " + ex); }
    }

    /// <summary>Start mit Windows: Fenster nicht anzeigen, nur vorbereiten; alles andere läuft sofort.</summary>
    public void StartQuiet()
    {
        new WindowInteropHelper(this).EnsureHandle();
        Log.Write("Start mit Windows: Fenster wird erst beim Öffnen gezeichnet");
        RunReady();
        _ = EnsureReachableAsync();
    }

    /// <summary>Sofort ausführen, wenn das Fenster zu sehen ist; sonst (Start mit Windows) beim ersten Anzeigen.</summary>
    private void WhenShown(Action a)
    {
        if (IsVisible) { a(); return; }
        DependencyPropertyChangedEventHandler? h = null;
        h = (_, _) =>
        {
            if (!IsVisible) return;
            IsVisibleChanged -= h!;
            Dispatcher.BeginInvoke(a);
        };
        IsVisibleChanged += h;
    }

    public bool TrayReady => _tray == null || _tray.Visible;

    /// <summary>Nach dem Hochfahren mit Ladebildschirm öffnen.</summary>
    public void OpenFromBoot()
    {
        if (!IsVisible || WindowState == WindowState.Minimized) BringToFront();
    }

    /// <summary>Ohne Symbol im Infobereich wäre der Launcher unerreichbar: dann nach kurzer Wartezeit minimiert in die Taskleiste.</summary>
    private async Task EnsureReachableAsync()
    {
        var tries = _tray == null ? 4 : 12;
        for (var i = 0; i < tries && _tray?.Visible != true && !IsVisible; i++) await Task.Delay(5000);
        if (_tray?.Visible == true || IsVisible) return;
        Log.Write("Kein Symbol im Infobereich: minimiert in die Taskleiste");
        ShowActivated = false;
        WindowState = WindowState.Minimized;
        Show();
    }

    private void InitRenderGuard()
    {
        Loaded += (_, _) => RunReady();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        Closed += (_, _) =>
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
        };
        IsVisibleChanged += (_, _) => OnShown();
        StateChanged += (_, _) => OnShown();
    }

    private void OnShown()
    {
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        RenderOnShow();
        WatchFirstRender();
    }

    /// <summary>Wächter: Wird das Fenster nach dem Öffnen nicht fertig, Grafik neu anlegen, notfalls neu starten.</summary>
    private async void WatchFirstRender()
    {
        if (IsLoaded || _watching) return;
        _watching = true;
        try
        {
            await Task.Delay(5000);
            if (IsLoaded || !IsVisible) return;
            Log.Write("Fenster nach 5 s nicht gezeichnet: Grafikausgabe wird neu angelegt");
            SetRenderMode(RenderMode.SoftwareOnly);
            InvalidateVisual();
            UpdateLayout();
            await Task.Delay(4000);
            if (IsLoaded || !IsVisible) { if (IsLoaded) Log.Write("Fenster jetzt gezeichnet (Software)"); return; }
            if (_busy || _gameRunning) { Log.Write("Fenster weiterhin nicht gezeichnet, Spiel läuft: kein Neustart"); return; }
            Log.Write("Fenster weiterhin nicht gezeichnet: Launcher startet neu");
            RestartSelf();
        }
        finally { _watching = false; }
    }

    private void RestartSelf()
    {
        if (UiTestMode.Active) { UiTestMode.Log("RESTART blocked (a restart would start the real launcher without test arguments)"); return; }
        try
        {
            ((App)Application.Current).ReleaseSingleInstance();
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory });
        }
        catch (Exception ex) { Log.Write("restart: " + ex.Message); return; }
        _exiting = true;
        Application.Current.Shutdown();
    }

    private void RenderOnShow()
    {
        if (!_renderPending) return;
        _renderPending = false;
        Log.Write("Grafikausgabe neu angelegt");
        Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            SetRenderMode(RenderMode.Default);
            InvalidateVisual();
            UpdateLayout();
        });
    }

    /// <summary>Nach Ruhezustand, Entsperren oder Bildschirmwechsel: sofort neu anlegen, wenn sichtbar, sonst beim nächsten Anzeigen.</summary>
    private void ResetRendering() => Dispatcher.BeginInvoke(() =>
    {
        if (!IsLoaded) return;
        _renderPending = true;
        SetRenderMode(RenderMode.SoftwareOnly);
        if (IsVisible && WindowState != WindowState.Minimized) RenderOnShow();
    });

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) ResetRendering();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => ResetRendering();

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)
            Dispatcher.BeginInvoke(() => { _sessionLocked = e.Reason == SessionSwitchReason.SessionLock; UpdateScene(); });
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
            ResetRendering();
    }

    private void SetRenderMode(RenderMode mode)
    {
        try
        {
            if (PresentationSource.FromVisual(this) is HwndSource { CompositionTarget: { } target } && target.RenderMode != mode)
                target.RenderMode = mode;
        }
        catch (Exception ex) { Log.Write("RenderMode: " + ex.Message); }
        UpdateScene();
    }
}
