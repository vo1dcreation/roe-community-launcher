using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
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

        // Die Schräge der Startleiste folgt dem ersten sichtbaren Knopf
        BarEdge.SizeChanged += (_, _) => UpdateBarCut();
        foreach (var button in BarButtons)
        {
            button.SizeChanged += (_, _) => UpdateBarCut();
            button.IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(UpdateBarCut, DispatcherPriority.Loaded);
        }
    }

    private Button[] BarButtons => new[] { ReplaysButton, AdminButton, SteamPlayButton, PlayButton };

    /// <summary>
    /// Schräge endet 28 links vom ersten sichtbaren Knopf, frühestens bei 120. Gemessen in den Koordinaten
    /// der Leiste, stimmt daher auch gespiegelt (Arabisch) und verkleinert.
    /// </summary>
    private void UpdateBarCut()
    {
        // Die Knöpfe sind um 14° geschert: links unten ragen sie um die halbe Höhe × tan 14° über ihren Rahmen hinaus
        var lefts = BarButtons.Where(b => b.IsVisible && b.ActualWidth > 0)
            .Select(b => b.TranslatePoint(new Point(0, 0), BarEdge).X - Math.Tan(14 * Math.PI / 180) * b.ActualHeight / 2)
            .ToList();
        if (lefts.Count > 0) BarEdge.CutX = Math.Max(120, lefts.Min() - Controls.StartBarEdge.CutWidth - 28);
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
