using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>Bewegter Hintergrund und Lauflicht der Startleiste: laufen nur, wenn sie auch jemand sieht.</summary>
public partial class MainWindow
{
    private bool _sessionLocked;

    private void InitScene()
    {
        RenderCapability.TierChanged += OnTierChanged;
        Closed += (_, _) => RenderCapability.TierChanged -= OnTierChanged;
        Activated += (_, _) => UpdateScene();
        Deactivated += (_, _) => UpdateScene();
        StateChanged += (_, _) => UpdateScene();
        IsVisibleChanged += (_, _) => UpdateScene();
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        Closed += (_, _) => SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
    }

    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) Dispatcher.BeginInvoke(UpdateScene);
    }

    private void OnTierChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(UpdateScene);

    private void UpdateScene()
    {
        if (!IsInitialized) return;
        var play = PlayPage.Visibility == Visibility.Visible;
        var software = PresentationSource.FromVisual(this) is HwndSource { CompositionTarget.RenderMode: RenderMode.SoftwareOnly };
        var playing = _u.AnimBackground && play && !_gameRunning && !Away && !_sessionLocked && IsActive && SystemParameters.ClientAreaAnimation
            && RenderCapability.Tier >> 16 >= 1 && !software && !UiTestMode.Active;
        Scene.Calm = !play;
        Scene.IsPlaying = BarEdge.IsPlaying = playing;
    }
}
