using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace ROECommunityLauncher.Controls;

/// <summary>
/// Bewegter Hintergrund (eine Szene auf 1600×900, füllt die Fläche).
/// <c>IsPlaying</c> startet bzw. pausiert die Bewegung, <c>Calm</c> dunkelt die Szene ab (alle Seiten außer Play).
/// </summary>
public sealed class SceneBackground : Grid
{
    public static readonly DependencyProperty IsPlayingProperty =
        DependencyProperty.Register(nameof(IsPlaying), typeof(bool), typeof(SceneBackground),
            new PropertyMetadata(false, (d, _) => ((SceneBackground)d).UpdatePlayback()));

    public static readonly DependencyProperty CalmProperty =
        DependencyProperty.Register(nameof(Calm), typeof(bool), typeof(SceneBackground),
            new PropertyMetadata(false, (d, _) => ((SceneBackground)d).UpdateCalm()));

    private const double CalmOpacity = 0.78;

    private readonly ISceneSet _scene;
    private readonly Storyboard _story;
    private readonly Rectangle _shade;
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
    public bool Calm { get => (bool)GetValue(CalmProperty); set => SetValue(CalmProperty, value); }

    public SceneBackground()
    {
        IsHitTestVisible = false;
        Focusable = false;
        FlowDirection = FlowDirection.LeftToRight;
        ClipToBounds = true;

        var night = new SolidColorBrush(Color.FromRgb(0x07, 0x0C, 0x13));
        night.Freeze();
        Background = night;

        var scene = _scene = new DioneScene();
        Children.Add(new Viewbox
        {
            Stretch = Stretch.UniformToFill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = scene.Build(),
        });
        _story = scene.CreateStoryboard();
        Timeline.SetDesiredFrameRate(_story, 30);

        _shade = new Rectangle { Fill = night, Opacity = 0 };
        Children.Add(_shade);

        Loaded += (_, _) => UpdatePlayback();
        Unloaded += (_, _) => StopPlayback();
    }

    private void UpdatePlayback()
    {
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

    private void UpdateCalm()
    {
        _scene.SetCalm(Calm);
        var from = _shade.Opacity;
        var to = Calm ? CalmOpacity : 0;
        _shade.BeginAnimation(OpacityProperty, null);
        _shade.Opacity = to;
        if (IsPlaying)
            _shade.BeginAnimation(OpacityProperty,
                new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(250)) { FillBehavior = FillBehavior.Stop });
    }
}

/// <summary>Eine austauschbare Szene (z. B. je Saison-Karte). Erst <c>Build</c>, dann <c>CreateStoryboard</c>.</summary>
internal interface ISceneSet
{
    UIElement Build();
    Storyboard CreateStoryboard();
    /// <summary>Ruhige Darstellung: bewegte Einzelteile ausblenden (sie stünden sonst zwischen den Kästen).</summary>
    void SetCalm(bool calm);
}

/// <summary>Mt. Dione bei Nacht: Himmel, Wolken, Berge, Hubschrauber, Seilbahn und Leuchtfackel.</summary>
internal sealed class DioneScene : ISceneSet
{
    private const string ShiftX = "(UIElement.RenderTransform).(TranslateTransform.X)";

    private readonly Storyboard _story = new();

    public Storyboard CreateStoryboard() => _story;

    /// <summary>Seilbahn samt Seil, Hubschrauber und Leuchtfackel.</summary>
    private readonly List<UIElement> _movers = new();

    public void SetCalm(bool calm)
    {
        // Visibility, weil die Deckkraft teils von der Animation belegt ist
        foreach (var mover in _movers) mover.Visibility = calm ? Visibility.Hidden : Visibility.Visible;
    }

    public UIElement Build()
    {
        var root = new Canvas { Width = 1600, Height = 900, ClipToBounds = true };
        root.Children.Add(BuildLandscape());
        root.Children.Add(BuildVeil());
        var cable = BuildCableCar();
        var flare = BuildFlare();
        _movers.Add(cable);
        _movers.Add(flare);
        root.Children.Add(cable);
        root.Children.Add(flare);
        root.Children.Add(BuildMist());
        return root;
    }

    // ---------- Landschaft mit langsamer Fahrt ----------

    private Canvas BuildLandscape()
    {
        var move = new TranslateTransform(-7, 0);
        var zoom = new ScaleTransform(1.015, 1.015, 960, 360);
        var land = new Canvas { Width = 1600, Height = 900, RenderTransform = new TransformGroup { Children = { move, zoom } } };

        const string part = "(UIElement.RenderTransform).(TransformGroup.Children)";
        Animate(land, part + "[0].(TranslateTransform.X)", Swing(-7, 9, 38));
        Animate(land, part + "[0].(TranslateTransform.Y)", Swing(0, 3, 38));
        Animate(land, part + "[1].(ScaleTransform.ScaleX)", Swing(1.015, 1.045, 38));
        Animate(land, part + "[1].(ScaleTransform.ScaleY)", Swing(1.015, 1.045, 38));

        Put(land, Picture("dione-sky.jpg", 1600, 900), 0, 0);

        var glow = Picture("dione-glow.png", 1600, 900);
        glow.Opacity = 0.8;
        // Vorlauf so, dass die Bewegung beim Standbild-Wert (0,8) einsetzt
        Animate(glow, new PropertyPath(UIElement.OpacityProperty), Swing(0.58, 1, 9, -4.7));
        Put(land, glow, 0, 0);

        var clouds = Load("dione-clouds.png");
        Put(land, Clouds(clouds, 420, 0.6, 95, 0), 0, 60);
        Put(land, Clouds(clouds, 330, 0.38, 150, 60), 0, -10);

        Put(land, Picture("dione-ridge-far.png", 1600, 420), 0, 14);
        var helicopter = BuildHelicopter();
        _movers.Add(helicopter);
        land.Children.Add(helicopter);
        Put(land, Picture("dione-ridge-mid.png", 1600, 420), 0, 14);
        Put(land, Picture("dione-mountain.png", 1600, 900), 0, 16);
        return land;
    }

    /// <summary>Gekachelter Wolkenstreifen; wandert eine Kachelbreite und beginnt nahtlos von vorn.</summary>
    private Rectangle Clouds(ImageSource image, double tileHeight, double opacity, double seconds, double lead)
    {
        var brush = new ImageBrush(image)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 1600, tileHeight),
            Stretch = Stretch.Fill,
        };
        brush.Freeze();
        var strip = new Rectangle
        {
            Width = 3200,
            Height = 420,
            Fill = brush,
            Opacity = opacity,
            RenderTransform = new TranslateTransform(-1600 + 1600 * lead / seconds, 0),
        };
        RenderOptions.SetBitmapScalingMode(strip, BitmapScalingMode.LowQuality);
        var run = new DoubleAnimation(-1600, 0, TimeSpan.FromSeconds(seconds))
        {
            BeginTime = TimeSpan.FromSeconds(-lead),
            RepeatBehavior = RepeatBehavior.Forever,
        };
        Animate(strip, ShiftX, run);
        return strip;
    }

    // ---------- Hubschrauber ----------

    private Canvas BuildHelicopter()
    {
        var turn = new RotateTransform(-3, 56, 22);
        var move = new TranslateTransform(560, 250);
        var heli = new Canvas { Opacity = 0, RenderTransform = new TransformGroup { Children = { turn, move } } };

        const string part = "(UIElement.RenderTransform).(TransformGroup.Children)";
        Animate(heli, part + "[0].(RotateTransform.Angle)",
            Track(46, (0, -3), (1.84, -3), (7.36, 0), (11.04, 3), (18.4, 3), (26.68, 1), (46, 1)));
        Animate(heli, part + "[1].(TranslateTransform.X)",
            Track(46, (0, 560), (1.84, 560), (7.36, 740), (11.04, 880), (18.4, 1180), (26.68, 1560), (46, 1560)));
        Animate(heli, part + "[1].(TranslateTransform.Y)",
            Track(46, (0, 250), (1.84, 250), (7.36, 176), (11.04, 160), (18.4, 146), (26.68, 118), (46, 118)));
        // Im Standbild unsichtbar, sobald die Szene läuft sichtbar
        Animate(heli, new PropertyPath(UIElement.OpacityProperty), new DoubleAnimation(1, 1, TimeSpan.FromSeconds(1)));

        // Zeichnung im Raster 1150×440, auf 112×44 eingepasst
        var scale = 112.0 / 1150;
        var drawing = new Canvas
        {
            RenderTransform = Frozen(new MatrixTransform(scale, 0, 0, scale, 0, (44 - 440 * scale) / 2)),
        };
        var hull = new Canvas { RenderTransform = Frozen(new RotateTransform(-1, 575, 200)) };
        var dark = Solid("#05080d");

        hull.Children.Add(Shape("M75 205L62 92H92L124 205L455 220C500 185 560 168 650 168C780 168 880 220 882 290C884 335 830 352 760 352H560C500 352 455 330 445 288Z", dark));
        hull.Children.Add(Shape("M645 130H671V175H645Z", dark));
        hull.Children.Add(Shape("M632 230H725V290H632ZM778 220C830 235 850 265 855 298H778Z", Solid("#1b2a3a")));
        var skids = Shape("M548 340L528 375M728 352L742 392M440 370L820 402Q850 402 868 380", null);
        skids.Stroke = dark;
        skids.StrokeThickness = 11;
        skids.StrokeStartLineCap = PenLineCap.Round;
        skids.StrokeEndLineCap = PenLineCap.Round;
        hull.Children.Add(skids);

        var rotor = new Path
        {
            Data = Frozen(new EllipseGeometry(new Point(658, 134), 480, 9)),
            Fill = dark,
            RenderTransform = new ScaleTransform(1, 1, 658, 134),
        };
        Animate(rotor, "(UIElement.RenderTransform).(ScaleTransform.ScaleX)",
            new DoubleAnimation(1, 0.25, TimeSpan.FromSeconds(0.16)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        hull.Children.Add(rotor);
        var tail = Dot(74, 134, 46, dark);
        tail.Opacity = 0.35;
        hull.Children.Add(tail);
        drawing.Children.Add(hull);

        var blink = Dot(76, 207, 17, Solid("#ff3b30"));
        var flash = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(1.3), RepeatBehavior = RepeatBehavior.Forever };
        flash.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, At(0)));
        flash.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.15, At(0.234)));
        Animate(blink, new PropertyPath(UIElement.OpacityProperty), flash);
        drawing.Children.Add(blink);
        drawing.Children.Add(Dot(842, 350, 15, Solid("#ffe9b8")));
        heli.Children.Add(drawing);

        // Scheinwerferkegel
        var beam = Linear(new Point(0, 0), new Point(1, 0), BrushMappingMode.RelativeToBoundingBox,
            (Argb(0.5, 255, 226, 170), 0), (Argb(0, 255, 226, 170), 1));
        heli.Children.Add(Shape("M82 34.1L166 20V50L82 35.9Z", beam));
        return heli;
    }

    // ---------- Abdunklung und Nebel ----------

    /// <summary>Zwei Verläufe, in Fensterkoordinaten der Vorlage (um 80 nach rechts versetzt).</summary>
    private static Canvas BuildVeil()
    {
        var veil = new Canvas();
        var side = Linear(new Point(80, 0), new Point(1520, 0), BrushMappingMode.Absolute,
            (Night(0.75), 0.16), (Night(0.5), 0.36), (Night(0), 0.6));
        var down = Linear(new Point(0, 0), new Point(0, 900), BrushMappingMode.Absolute,
            (Night(0.34), 0), (Night(0.2), 0.26), (Night(0.52), 0.6), (Night(0.94), 1));
        veil.Children.Add(new Rectangle { Width = 1600, Height = 900, Fill = side });
        veil.Children.Add(new Rectangle { Width = 1600, Height = 900, Fill = down });
        return veil;
    }

    private Canvas BuildMist()
    {
        var mist = new Canvas { Clip = Frozen(new RectangleGeometry(new Rect(-312, 0, 1600, 330))) };
        mist.Children.Add(MistBand(false, 1, 46, -173.95, 173.95));
        mist.Children.Add(MistBand(true, 0.8, 67, 173.95, -173.95));
        Canvas.SetLeft(mist, 312);
        Canvas.SetTop(mist, 470);
        return mist;
    }

    private Canvas MistBand(bool mirrored, double opacity, double seconds, double from, double to)
    {
        var flip = new ScaleTransform(mirrored ? -1 : 1, 1, 966.4, 0);
        var move = new TranslateTransform(from, 0);
        var band = new Canvas { Opacity = opacity, RenderTransform = new TransformGroup { Children = { flip, move } } };
        Canvas.SetLeft(band, -362.4);
        Put(band, Cloudlet(579.8, 92.4, 0.13), 1353 - 579.8, 244.2 - 92.4);
        Put(band, Cloudlet(502.5, 112.2, 0.15), 463.9 - 502.5, 204.6 - 112.2);
        Animate(band, "(UIElement.RenderTransform).(TransformGroup.Children)[1].(TranslateTransform.X)", Swing(from, to, seconds));
        return band;
    }

    private static Ellipse Cloudlet(double rx, double ry, double alpha) => new()
    {
        Width = 2 * rx,
        Height = 2 * ry,
        Fill = Radial(0.5, (Argb(alpha, 170, 186, 205), 0), (Argb(0, 170, 186, 205), 1)),
    };

    // ---------- Seilbahn ----------

    private Canvas BuildCableCar()
    {
        var area = new Canvas { Clip = Frozen(new RectangleGeometry(new Rect(-312, 0, 1600, 120))) };
        Canvas.SetLeft(area, 312);
        Canvas.SetTop(area, 688);

        var wire = Shape("M-312 57.3L1288 9.62M-312 62.3L1288 14.62", null);
        wire.Stroke = Solid("#6b7889", 0.34);
        wire.StrokeThickness = 1;
        area.Children.Add(wire);

        // Standbild bei 46 % der Strecke
        var move = new TranslateTransform(418.4, 35.5);
        var car = new Canvas { RenderTransform = move };
        Canvas.SetLeft(car, -17);
        Canvas.SetTop(car, -3);
        Animate(car, ShiftX, new DoubleAnimation(-336, 1320, TimeSpan.FromSeconds(76))
        {
            BeginTime = TimeSpan.FromSeconds(-34.6),
            RepeatBehavior = RepeatBehavior.Forever,
        });
        Animate(car, "(UIElement.RenderTransform).(TranslateTransform.Y)", new DoubleAnimation(58, 8.6, TimeSpan.FromSeconds(76))
        {
            BeginTime = TimeSpan.FromSeconds(-34.6),
            RepeatBehavior = RepeatBehavior.Forever,
        });

        var cabin = new Canvas { RenderTransform = new RotateTransform(0, 17, 3.08) };
        Animate(cabin, "(UIElement.RenderTransform).(RotateTransform.Angle)", Swing(-2, 2, 3.4));

        // Weicher Schein statt Schlagschatten
        var halo = new Ellipse
        {
            Width = 50,
            Height = 42,
            Fill = Radial(0.5, (Argb(0.25, 255, 153, 0), 0), (Argb(0.17, 255, 153, 0), 0.5), (Argb(0, 255, 153, 0), 1)),
        };
        Put(cabin, halo, -8, 7.5);

        var hanger = Shape("M9 3H25M17 3V20", null);
        hanger.Stroke = Solid("#4d5866");
        hanger.StrokeThickness = 2;
        cabin.Children.Add(hanger);
        Put(cabin, new Rectangle { Width = 28, Height = 19, RadiusX = 2.5, RadiusY = 2.5, Fill = Solid("#e88a00") }, 3, 19);
        Put(cabin, new Rectangle { Width = 28, Height = 5, RadiusX = 2.5, RadiusY = 2.5, Fill = Solid("#ff9900") }, 3, 19);
        Put(cabin, new Rectangle { Width = 28, Height = 3, Fill = Solid("#a86200") }, 3, 35);
        cabin.Children.Add(Shape("M6.5 26H15V32H6.5ZM19 26H27.5V32H19Z", Solid("#ffd79a")));
        car.Children.Add(cabin);
        area.Children.Add(car);
        return area;
    }

    // ---------- Leuchtfackel ----------

    private Canvas BuildFlare()
    {
        var move = new TranslateTransform(-9, 100);
        var flare = new Canvas { Opacity = 0, RenderTransform = move };
        Canvas.SetLeft(flare, 772);

        Animate(flare, new PropertyPath(UIElement.OpacityProperty),
            Track(44, (0, 0), (9.68, 0), (11.44, 0.85), (28.16, 0.8), (31.68, 0), (44, 0)));
        Animate(flare, ShiftX,
            Track(44, (0, -9), (9.68, -9), (15.84, 3), (21.12, -4), (26.4, 4), (31.68, -2), (44, -2)));
        Animate(flare, "(UIElement.RenderTransform).(TranslateTransform.Y)",
            Track(44, (0, 100), (9.68, 100), (15.84, 275), (21.12, 450), (26.4, 620), (31.68, 778), (44, 778)));

        var glow = new Ellipse
        {
            Width = 110,
            Height = 110,
            Fill = Radial(0.7071, (Argb(0.2, 255, 150, 60), 0), (Argb(0.06, 255, 130, 40), 0.5), (Argb(0, 255, 130, 40), 0.7)),
        };
        Flicker(glow, 2.3);
        Put(flare, glow, -55, -55);

        var trail = new Rectangle
        {
            Width = 6,
            Height = 62,
            RadiusX = 3,
            RadiusY = 3,
            Fill = Linear(new Point(0, 1), new Point(0, 0), BrushMappingMode.RelativeToBoundingBox,
                (Argb(0.26, 255, 190, 130), 0), (Argb(0, 255, 190, 130), 1)),
            RenderTransform = Frozen(new RotateTransform(4, 3, 62)),
        };
        Put(flare, trail, -3, -64);

        var core = new Ellipse
        {
            Width = 10,
            Height = 10,
            Fill = Radial(0.7071, (Argb(0.95, 255, 236, 200), 0), (Argb(0.75, 255, 180, 90), 0.35), (Argb(0, 255, 180, 90), 0.72)),
        };
        Flicker(core, 1.5);
        Put(flare, core, -5, -5);
        return flare;
    }

    private void Flicker(UIElement target, double seconds)
    {
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(seconds), RepeatBehavior = RepeatBehavior.Forever };
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0.85, At(0)));
        a.KeyFrames.Add(Eased(0.6, 0.3 * seconds));
        a.KeyFrames.Add(Eased(1, 0.55 * seconds));
        a.KeyFrames.Add(Eased(0.7, 0.78 * seconds));
        a.KeyFrames.Add(Eased(0.85, seconds));
        Animate(target, new PropertyPath(UIElement.OpacityProperty), a);
    }

    // ---------- Hilfen: Bewegung ----------

    private void Animate(DependencyObject target, string path, Timeline animation) =>
        Animate(target, new PropertyPath(path), animation);

    private void Animate(DependencyObject target, PropertyPath path, Timeline animation)
    {
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, path);
        _story.Children.Add(animation);
    }

    private static KeyTime At(double seconds) => KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds));

    /// <summary>Schlüsselbild mit „ease-in-out“.</summary>
    private static SplineDoubleKeyFrame Eased(double value, double seconds) =>
        new(value, At(seconds), new KeySpline(0.42, 0, 0.58, 1));

    /// <summary>Hin und zurück, endlos.</summary>
    private static DoubleAnimationUsingKeyFrames Swing(double from, double to, double seconds, double begin = 0)
    {
        var a = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds(seconds),
            BeginTime = TimeSpan.FromSeconds(begin),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
        };
        a.KeyFrames.Add(new LinearDoubleKeyFrame(from, At(0)));
        a.KeyFrames.Add(Eased(to, seconds));
        return a;
    }

    /// <summary>Gleichförmige Schlüsselbilder (Zeit in Sekunden, Wert), endlos wiederholt.</summary>
    private static DoubleAnimationUsingKeyFrames Track(double seconds, params (double Time, double Value)[] keys)
    {
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(seconds), RepeatBehavior = RepeatBehavior.Forever };
        foreach (var (time, value) in keys) a.KeyFrames.Add(new LinearDoubleKeyFrame(value, At(time)));
        return a;
    }

    // ---------- Hilfen: Zeichnen ----------

    private static T Frozen<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }

    private static void Put(Canvas canvas, UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        canvas.Children.Add(element);
    }

    private static BitmapImage Load(string file)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri("pack://application:,,,/Assets/Scene/" + file, UriKind.Absolute);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static Image Picture(string file, double width, double height)
    {
        var picture = new Image { Source = Load(file), Width = width, Height = height, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.LowQuality);
        return picture;
    }

    private static Path Shape(string data, Brush? fill) => new() { Data = Frozen(Geometry.Parse(data)), Fill = fill };

    private static Path Dot(double x, double y, double r, Brush fill) =>
        new() { Data = Frozen(new EllipseGeometry(new Point(x, y), r, r)), Fill = fill };

    private static Color Argb(double alpha, byte r, byte g, byte b) => Color.FromArgb((byte)Math.Round(alpha * 255), r, g, b);

    private static Color Night(double alpha) => Argb(alpha, 0x07, 0x0C, 0x13);

    private static SolidColorBrush Solid(string hex, double opacity = 1) =>
        Frozen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = opacity });

    private static LinearGradientBrush Linear(Point start, Point end, BrushMappingMode mode, params (Color Color, double Offset)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end, MappingMode = mode };
        foreach (var (color, offset) in stops) brush.GradientStops.Add(new GradientStop(color, offset));
        return Frozen(brush);
    }

    private static RadialGradientBrush Radial(double radius, params (Color Color, double Offset)[] stops)
    {
        var brush = new RadialGradientBrush { RadiusX = radius, RadiusY = radius };
        foreach (var (color, offset) in stops) brush.GradientStops.Add(new GradientStop(color, offset));
        return Frozen(brush);
    }
}
