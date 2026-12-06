using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Schutz gegen ein schwarzes Fenster. Beim Start mit Windows legt WPF die Grafikausgabe an, bevor Grafiktreiber
/// und Bildschirm ganz bereit sind; nach Ruhezustand oder Bildschirmwechsel kann dasselbe passieren. Solange das
/// Fenster versteckt ist, zeichnet es deshalb in Software, und beim Anzeigen wird die Grafikausgabe frisch angelegt.
/// </summary>
public partial class MainWindow
{
    private bool _renderPending;

    private void InitRenderGuard()
    {
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        Closed += (_, _) =>
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
        };
        IsVisibleChanged += (_, _) => { if (IsVisible && WindowState != WindowState.Minimized) RenderOnShow(); };
        StateChanged += (_, _) => { if (IsVisible && WindowState != WindowState.Minimized) RenderOnShow(); };
    }

    /// <summary>Für den versteckten Start: bis zum ersten Anzeigen nur in Software zeichnen.</summary>
    private void RenderQuietly()
    {
        _renderPending = true;
        SetRenderMode(RenderMode.SoftwareOnly);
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
        RenderQuietly();
        if (IsVisible && WindowState != WindowState.Minimized) RenderOnShow();
    });

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) ResetRendering();
    }

    private void OnDisplayChanged(object? sender, EventArgs e) => ResetRendering();

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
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
    }
}
