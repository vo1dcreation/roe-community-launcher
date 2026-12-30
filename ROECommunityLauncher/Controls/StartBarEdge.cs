using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace ROECommunityLauncher.Controls;

/// <summary>
/// Fläche der Startleiste mit schräger Stufe, dünner Verlaufslinie und Lauflicht.
/// Die Schräge bleibt bei <c>CutX</c> und hat Neigung und Rundung der Knöpfe daneben; der rechte Teil reicht bis zur tatsächlichen Breite.
/// </summary>
public sealed class StartBarEdge : Grid
{
    public static readonly DependencyProperty IsPlayingProperty =
        DependencyProperty.Register(nameof(IsPlaying), typeof(bool), typeof(StartBarEdge),
            new PropertyMetadata(false, (d, _) => ((StartBarEdge)d).UpdatePlayback()));

    public static readonly DependencyProperty CutXProperty =
        DependencyProperty.Register(nameof(CutX), typeof(double), typeof(StartBarEdge),
            new PropertyMetadata(450.0, (d, _) => ((StartBarEdge)d).Rebuild()));

    // Linie: untere und obere Höhe (Mitte), Stärke, Eckenradius (klein, damit die Neigung zu sehen bleibt)
    internal const double Low = 30.75, High = 0.75, Thickness = 1.5, Corner = 5;

    /// <summary>Breite der Schräge: Neigung der Knöpfe (14°), unten 1 px weiter außen, damit sie trotz der Rundungen so schräg wirkt.</summary>
    public static readonly double CutWidth = (Low - High) * Math.Tan(14 * Math.PI / 180) + 1;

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
    private TimeSpan _position;   // Stand beim Anhalten, damit es dort weitergeht
    private bool _halted;

    public bool IsPlaying { get => (bool)GetValue(IsPlayingProperty); set => SetValue(IsPlayingProperty, value); }

    /// <summary>
    /// Ganz anhalten statt pausieren (zeigt das Standbild). Eine pausierte Animation fordert bei WPF weiter Takte an,
    /// hier 30 pro Sekunde; angehalten arbeitet nichts mehr. Wirkt nur, solange <c>IsPlaying</c> aus ist.
    /// </summary>
    public bool IsHalted
    {
        get => _halted;
        set { if (_halted == value) return; _halted = value; UpdatePlayback(); }
    }
    public double CutX { get => (double)GetValue(CutXProperty); set => SetValue(CutXProperty, value); }

    public StartBarEdge()
    {
        IsHitTestVisible = false;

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

        _panel.Data = Edge(x, width, height);

        // Linie als Fläche, damit Verlauf und Lauflicht sie genau füllen
        var pen = new Pen(Brushes.Black, Thickness);
        pen.Freeze();
        var edge = Edge(x, width, null).GetWidenedPathGeometry(pen);
        edge.Freeze();
        _line.Data = edge;
        _glow.Data = edge;
        _light.Data = edge;

        // Der Verlauf wandert mit der Schräge, damit das Orange auf ihr bleibt
        _lineBrush.StartPoint = new Point(x + CutWidth / 2 - 462, 0);
        _lineBrush.EndPoint = new Point(x + CutWidth / 2 - 462 + 1208, 0);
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
                if (_position > TimeSpan.Zero) _story.Seek(this, _position, TimeSeekOrigin.BeginTime);
            }
        }
        else if (IsHalted) StopPlayback();
        else if (_started) _story.Pause(this);
    }

    private void StopPlayback()
    {
        if (!_started) return;
        _position = _story.GetCurrentTime(this) ?? TimeSpan.Zero;
        _story.Remove(this);
        _started = false;
    }

    /// <summary>Kante mit zwei runden Knicken; mit <paramref name="bottom"/> geschlossen als Fläche bis dorthin.</summary>
    private static StreamGeometry Edge(double x, double width, double? bottom)
    {
        // Abstand vom Knick bis zum Beginn der Rundung: r · tan(halber Richtungswechsel)
        var t = Corner * Math.Tan(Math.Atan2(Low - High, CutWidth) / 2);
        var up = new Vector(CutWidth, High - Low);
        up.Normalize();
        up *= t;
        var lower = new Point(x, Low);
        var upper = new Point(x + CutWidth, High);
        var round = new Size(Corner, Corner);

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(new Point(0, Low), bottom != null, bottom != null);
            context.LineTo(new Point(lower.X - t, Low), true, false);
            context.ArcTo(lower + up, round, 0, false, SweepDirection.Counterclockwise, true, false);
            context.LineTo(upper - up, true, false);
            context.ArcTo(new Point(upper.X + t, High), round, 0, false, SweepDirection.Clockwise, true, false);
            context.LineTo(new Point(Math.Max(width, upper.X + t), High), true, false);
            if (bottom is { } b)
            {
                context.LineTo(new Point(Math.Max(width, upper.X + t), b), true, false);
                context.LineTo(new Point(0, b), true, false);
            }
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
