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
    /// <summary>Nur aus dem Vordergrund oder auf einer anderen Seite: kurz pausieren (kein Sprung im Bild), danach ganz anhalten.</summary>
    private readonly DispatcherTimer _sceneHalt = new() { Interval = TimeSpan.FromSeconds(20) };

    private void InitScene()
    {
        RenderCapability.TierChanged += OnTierChanged;
        Closed += (_, _) => RenderCapability.TierChanged -= OnTierChanged;
        _sceneHalt.Tick += (_, _) => { _sceneHalt.Stop(); Scene.IsHalted = BarEdge.IsHalted = true; };
        Closed += (_, _) => _sceneHalt.Stop();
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
    /// Die Schräge läuft parallel zum ersten sichtbaren Knopf, im selben Abstand wie die Linie über den Knöpfen; frühestens bei 120.
    /// Gemessen in den Koordinaten der Leiste, stimmt daher auch gespiegelt (Arabisch) und verkleinert.
    /// </summary>
    private void UpdateBarCut()
    {
        const double angle = 14 * Math.PI / 180;
        var ends = BarButtons.Where(b => b.IsVisible && b.ActualWidth > 0).Select(b =>
        {
            var top = b.TranslatePoint(new Point(0, 0), BarEdge);
            var gap = top.Y - Controls.StartBarEdge.High;
            // Knöpfe sind um ihre Mitte geschert: linke Kante bis zur Höhe der Linie verlängern, dann um den Abstand nach links
            var edge = top.X + Math.Tan(angle) * (b.ActualHeight / 2 + gap);
            return edge - gap / Math.Cos(angle);
        }).ToList();
        if (ends.Count > 0) BarEdge.CutX = Math.Max(120, ends.Min() - Controls.StartBarEdge.CutWidth);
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
        // Im Spiel, minimiert, im Infobereich oder gesperrt sofort anhalten: Pausieren allein kostet weiter 30 Takte je Sekunde
        var halt = _gameRunning || Away || _sessionLocked || !_u.AnimBackground;
        _sceneHalt.Stop();
        Scene.IsPlaying = BarEdge.IsPlaying = playing;
        if (playing || halt) Scene.IsHalted = BarEdge.IsHalted = halt;
        else if (!Scene.IsHalted) _sceneHalt.Start();
    }
}
