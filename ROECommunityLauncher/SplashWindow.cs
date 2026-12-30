using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Ladebildschirm beim Start: randloses Fenster mit dem Hintergrundbild, dem Metall-Logo (blendet heranzoomend ein,
/// eine Lichtkante läuft darüber), leichtem Schneesturm und einem Ladebalken mit Statustext in der Launcher-Sprache.
/// Nur sichtbar, während der Launcher startet; nicht beim Start mit Windows (--tray).
/// </summary>
public sealed class SplashWindow : Window
{
    private const double W = 760, H = 428;
    private readonly Canvas _snow = new() { IsHitTestVisible = false };
    private readonly List<(Ellipse E, double X, double Y, double Vy, double Ph, int Layer)> _flakes = new();
    private readonly TextBlock _status;
    private readonly Border _bar;
    private readonly DateTime _start = DateTime.UtcNow;
    private readonly string[] _texts = { Loc.T("sp_status_1"), Loc.T("sp_status_2"), Loc.T("sp_status_3"), Loc.T("sp_status_4") };

    /// <summary>Wie lange der Ladebildschirm mindestens zu sehen ist.</summary>
    public static readonly TimeSpan MinDuration = TimeSpan.FromSeconds(1.9);

    public SplashWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;
        Title = "RoE Community Launcher";
        Width = W + 40; Height = H + 40;   // Platz für den Schatten
        try { Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/app.ico")); } catch { }
        FlowDirection = Loc.I.Flow;

        var root = new Grid { Width = W, Height = H, ClipToBounds = true };
        var frame = new Border
        {
            CornerRadius = new CornerRadius(8), Child = root, Margin = new Thickness(20),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.55, Color = Colors.Black }
        };
        root.Clip = new RectangleGeometry(new Rect(0, 0, W, H), 8, 8);

        // Hintergrund
        root.Children.Add(new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/Assets/wallpaper.jpg")), Stretch = Stretch.UniformToFill,
            FlowDirection = FlowDirection.LeftToRight
        });
        root.Children.Add(new Border { Background = new RadialGradientBrush(Color.FromArgb(0x70, 6, 11, 17), Colors.Transparent) { RadiusX = 0.45, RadiusY = 0.55 } });

        // Schnee hinter dem Logo (Ebenen 0 und 1), vorne die großen Flocken (Ebene 2)
        var snowFront = new Canvas { IsHitTestVisible = false };
        root.Children.Add(_snow);

        // Logo mit Lichtkante
        var logoSrc = new BitmapImage(new Uri("pack://application:,,,/Assets/splash-logo.png"));
        var logoGrid = new Grid { Width = 260, Height = 265, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 44, 0, 0), FlowDirection = FlowDirection.LeftToRight };
        logoGrid.Children.Add(new Image { Source = logoSrc, Stretch = Stretch.Uniform });
        var shineMove = new TranslateTransform(-400, 0);
        var shine = new Rectangle
        {
            Width = 120, Height = 400, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Fill = new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0, 255, 255, 255), 0), new(Color.FromArgb(0x8C, 255, 255, 255), 0.5), new(Color.FromArgb(0, 255, 255, 255), 1)
            }, 0),
            RenderTransform = new TransformGroup { Children = { new RotateTransform(20), shineMove } }
        };
        // Maske in festen Koordinaten des Logos: relativ zur Begrenzung würde WPF sie über den ganzen (gedrehten) Lichtstreifen
        // ziehen, und die Kante liefe sichtbar neben dem Logo.
        var shineHost = new Grid
        {
            Width = 260, Height = 265, ClipToBounds = true,
            OpacityMask = new ImageBrush(logoSrc) { Stretch = Stretch.Uniform, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 260, 265) }
        };
        shineHost.Clip = new RectangleGeometry(new Rect(0, 0, 260, 265));
        shineHost.Children.Add(shine);
        logoGrid.Children.Add(shineHost);
        var scale = new ScaleTransform(0.86, 0.86);
        logoGrid.RenderTransformOrigin = new Point(0.5, 0.5);
        logoGrid.RenderTransform = scale;
        logoGrid.Opacity = 0;
        root.Children.Add(logoGrid);
        root.Children.Add(snowFront);

        // Ladebalken + Status
        var bottom = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 40), Opacity = 0 };
        var track = new Grid { Width = 220, Height = 4, FlowDirection = Loc.I.Flow };
        track.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x35, 0x42)), CornerRadius = new CornerRadius(2) });
        _bar = new Border { Background = (Brush)Application.Current.FindResource("OrangeBrush"), CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 4 };
        track.Children.Add(_bar);
        bottom.Children.Add(track);
        _status = new TextBlock
        {
            Text = _texts[0], Foreground = new SolidColorBrush(Color.FromRgb(0x98, 0xA1, 0xAD)), FontSize = 14, Margin = new Thickness(0, 10, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center, FontFamily = (FontFamily)Application.Current.FindResource("AppFont")
        };
        bottom.Children.Add(_status);
        root.Children.Add(bottom);
        Content = frame;

        // Schneeflocken anlegen
        var rnd = new Random(7);
        var white = new SolidColorBrush(Color.FromRgb(235, 242, 250)); white.Freeze();
        foreach (var (count, layer, min, max, op) in new[] { (90, 0, 1.4, 2.6, 0.45), (55, 1, 2.4, 3.8, 0.65), (18, 2, 4.2, 6.5, 0.8) })
            for (int i = 0; i < count; i++)
            {
                var d = min + rnd.NextDouble() * (max - min);
                var e = new Ellipse { Width = d, Height = d, Fill = white, Opacity = op };
                if (layer == 2) e.Effect = new BlurEffect { Radius = 1.5 };
                (layer == 2 ? snowFront : _snow).Children.Add(e);
                _flakes.Add((e, rnd.NextDouble() * W, rnd.NextDouble() * H, (layer + 1) * 26 + rnd.NextDouble() * 10, rnd.NextDouble() * 6.28, layer));
            }

        Loaded += (_, _) =>
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var t06 = TimeSpan.FromSeconds(0.6);
            logoGrid.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, t06) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.86, 1, t06) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1, t06) { EasingFunction = ease });
            bottom.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.4)) { BeginTime = TimeSpan.FromSeconds(0.3) });
            shineMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-200, 420, TimeSpan.FromSeconds(0.9))
            { BeginTime = TimeSpan.FromSeconds(0.6), RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
            CompositionTarget.Rendering += OnFrame;
        };
        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= OnFrame;
            shineMove.BeginAnimation(TranslateTransform.XProperty, null);   // Endlosschleife beenden, sonst taktet sie bis zur Speicherbereinigung weiter
        };
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var t = (DateTime.UtcNow - _start).TotalSeconds;
        var gust = 1 + 0.35 * Math.Sin(t * 2 * Math.PI / 5);
        foreach (var f in _flakes)
        {
            var y = (f.Y + f.Vy * t) % (H + 20) - 10;
            var x = (f.X + f.Vy * 0.55 * gust * t + 8 * Math.Sin(t * 1.7 + f.Ph)) % (W + 20) - 10;
            Canvas.SetLeft(f.E, x); Canvas.SetTop(f.E, y);
        }
        // Ladebalken füllt sich über die Mindestdauer und wartet dann kurz vor dem Ende
        var p = Math.Min(t / (MinDuration.TotalSeconds + 0.6), 0.96);
        p = 1 - (1 - p) * (1 - p);
        _bar.Width = Math.Max(4, 220 * p);
        _status.Text = _texts[Math.Min((int)(p * _texts.Length), _texts.Length - 1)];
    }

    /// <summary>Balken voll, dann ausblenden und schließen.</summary>
    public void Finish()
    {
        CompositionTarget.Rendering -= OnFrame;
        _bar.Width = 220;
        _status.Text = _texts[^1];
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.25)) { BeginTime = TimeSpan.FromSeconds(0.15) };
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }
}
