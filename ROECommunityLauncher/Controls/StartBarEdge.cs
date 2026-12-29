using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace ROECommunityLauncher.Controls;

/// <summary>
/// Fläche der Startleiste mit schräger Stufe, dünner Verlaufslinie und Lauflicht.
/// Die Schräge bleibt bei <c>CutX</c>, der rechte Teil reicht bis zur tatsächlichen Breite.
/// </summary>
public sealed class StartBarEdge : Grid
{
    public static readonly DependencyProperty IsPlayingProperty =
        DependencyProperty.Register(nameof(IsPlaying), typeof(bool), typeof(StartBarEdge),
            new PropertyMetadata(false, (d, _) => ((StartBarEdge)d).UpdatePlayback()));

    public static readonly DependencyProperty CutXProperty =
        DependencyProperty.Register(nameof(CutX), typeof(double), typeof(StartBarEdge),
            new PropertyMetadata(450.0, (d, _) => ((StartBarEdge)d).Rebuild()));

    // Fortschritt des Lauflichts (0..1); unabhängig von der Breite, damit die Animation beim Vergrößern weiterläuft
    private static readonly DependencyProperty RunProperty =
        DependencyProperty.Register("Run", typeof(double), typeof(StartBarEdge),
            new PropertyMetadata(0.0, (d, _) => ((StartBarEdge)d).MoveLight()));

    private readonly Path _panel = new();
    private readonly Path _line = new();
    private readonly Path _glow = new();
    private readonly Path _light = new();
    private readonly LinearGradientBrush _lineBrush;
    private readonly TranslateTransform _shift = new(-60, 0);
    private readonly Storyboard _story = new();
    private bool _started;

    public bool IsPlaying { get => (bool)GetValue(IsPlayingProperty); set => SetValue(IsPlayingProperty, value); }
    public double CutX { get => (double)GetValue(CutXProperty); set => SetValue(CutXProperty, value); }

    public StartBarEdge()
    {
        IsHitTestVisible = false;
        FlowDirection = FlowDirection.LeftToRight;

        var fill = new SolidColorBrush(Color.FromRgb(0x09, 0x0E, 0x15));
        fill.Freeze();
        _panel.Fill = fill;

        var white = Color.FromRgb(0xFF, 0xFF, 0xFF);
        var orange = Color.FromRgb(0xFF, 0x99, 0x00);
        _lineBrush = Gradient(
            (white, 0.07, 0), (white, 0.1, 0.2), (orange, 0.55, 0.33), (orange, 0.9, 0.375),
            (orange, 0.9, 0.392), (orange, 0.5, 0.45), (white, 0.1, 0.6), (white, 0.07, 1));
        _line.Fill = _lineBrush;

        var light = Gradient(
            (orange, 0, 0), (orange, 0.12, 0.35), (orange, 0.5, 0.65),
            (Color.FromRgb(0xFF, 0xB6, 0x48), 0.95, 0.85), (Color.FromRgb(0xFF, 0xE0, 0xAD), 1, 0.92),
            (Color.FromRgb(0xFF, 0xD2, 0x8A), 0, 1));
        var shine = Gradient((orange, 0, 0), (orange, 0.08, 0.5), (orange, 0.45, 0.8), (orange, 0.75, 0.92), (orange, 0, 1));
        foreach (var brush in new[] { light, shine })
        {
            brush.StartPoint = new Point(-320, 0);
            brush.EndPoint = new Point(40, 0);
            brush.Transform = _shift;
        }

        _light.Fill = light;
        _light.Opacity = 0.8;
        // Schein: breiter Stift mit wenig Deckkraft statt Weichzeichner
        _glow.Fill = shine;
        _glow.Stroke = shine;
        _glow.StrokeThickness = 5;
        _glow.StrokeLineJoin = PenLineJoin.Round;
        _glow.Opacity = 0.3;
        _light.Visibility = Visibility.Hidden;
        _glow.Visibility = Visibility.Hidden;

        // Canvas, damit die Formen die Größe der Leiste nicht mitbestimmen
        var canvas = new Canvas();
        canvas.Children.Add(_panel);
        canvas.Children.Add(_line);
        canvas.Children.Add(_glow);
        canvas.Children.Add(_light);
        Children.Add(canvas);

        // 8-s-Schleife: 0,8 s warten, bis 4,4 s durchlaufen, dann Pause
        var run = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(8), RepeatBehavior = RepeatBehavior.Forever };
        run.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        run.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.8))));
        run.KeyFrames.Add(new SplineDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(4.4)), new KeySpline(0.42, 0, 0.5, 1)));
        run.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(8))));
        Storyboard.SetTarget(run, this);
        Storyboard.SetTargetProperty(run, new PropertyPath(RunProperty));
        _story.Children.Add(run);
        Timeline.SetDesiredFrameRate(_story, 30);

        Loaded += (_, _) => UpdatePlayback();
        Unloaded += (_, _) => StopPlayback();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Rebuild();
    }

    private void Rebuild()
    {
        var width = ActualWidth;
        var height = ActualHeight;
        var x = CutX;

        _panel.Data = Polygon(
            new Point(0, 24), new Point(x + 0.5, 24), new Point(x + 24, 1.5),
            new Point(width, 1.5), new Point(width, height), new Point(0, height));

        var edge = Polygon(
            new Point(0, 22.5), new Point(x - 0.1, 22.5), new Point(x + 23.4, 0), new Point(width, 0),
            new Point(width, 1.5), new Point(x + 24, 1.5), new Point(x + 0.5, 24), new Point(0, 24));
        _line.Data = edge;
        _glow.Data = edge;
        _light.Data = edge;

        // Der Verlauf wandert mit der Schräge, damit das Orange auf ihr bleibt
        _lineBrush.StartPoint = new Point(x - 450, 0);
        _lineBrush.EndPoint = new Point(x - 450 + 1208, 0);
        MoveLight();
    }

    private void MoveLight() => _shift.X = -60 + (double)GetValue(RunProperty) * (ActualWidth + 430);

    private void UpdatePlayback()
    {
        var visibility = IsPlaying ? Visibility.Visible : Visibility.Hidden;
        _light.Visibility = visibility;
        _glow.Visibility = visibility;

        if (IsPlaying)
        {
            if (_started) _story.Resume(this);
            else
            {
                _story.Begin(this, true);
                _started = true;
            }
        }
        else if (_started) _story.Pause(this);
    }

    private void StopPlayback()
    {
        if (!_started) return;
        _story.Remove(this);
        _started = false;
    }

    private static StreamGeometry Polygon(params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], true, true);
            context.PolyLineTo(points.Skip(1).ToList(), true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    private static LinearGradientBrush Gradient(params (Color Color, double Alpha, double Offset)[] stops)
    {
        var brush = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute };
        foreach (var (color, alpha, offset) in stops)
            brush.GradientStops.Add(new GradientStop(
                Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B), offset));
        return brush;
    }
}
