using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ROECommunityLauncher.Games;

/// <summary>
/// Spielfeld für Solitär: zeichnet einen <see cref="Klondike"/>-Stand und nimmt Ziehen und Ablegen sowie Klicks entgegen.
/// Ein Klick legt eine Karte an den besten Platz, Ziehen legt sie dort ab, wo man loslässt (sonst gleitet sie zurück).
/// Wird bei jeder Änderung komplett neu aufgebaut (höchstens 52 Karten), beim Ziehen werden nur Verschiebungen gesetzt.
/// </summary>
public sealed class SolitaireBoard : Canvas
{
    public const double CW = 96, CH = 134, Gap = 16, RowY = 162;
    private static readonly Brush Face = Frozen(Color.FromRgb(0xEE, 0xF2, 0xF6));
    private static readonly Brush FaceEdge = Frozen(Color.FromRgb(0xB8, 0xC2, 0xCD));
    private static readonly Brush RedInk = Frozen(Color.FromRgb(0xC8, 0x49, 0x0A));
    private static readonly Brush BlackInk = Frozen(Color.FromRgb(0x14, 0x1B, 0x24));
    private static readonly Brush BackFill = Frozen(Color.FromRgb(0x13, 0x1A, 0x23));
    private static readonly Brush BackEdge = Frozen(Color.FromRgb(0x2B, 0x35, 0x42));
    private static readonly Brush BackLine = Frozen(Color.FromArgb(0x59, 0xFF, 0x99, 0x00));
    private static readonly Brush SlotFill = Frozen(Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF));
    private static readonly Brush SlotEdge = Frozen(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
    private static readonly Brush SlotInk = Frozen(Color.FromArgb(0x2E, 0xE8, 0xED, 0xF2));
    private static readonly Brush Orange = Frozen(Color.FromRgb(0xFF, 0x99, 0x00));
    private static readonly Brush Bad = Frozen(Color.FromRgb(0xE5, 0x48, 0x4D));
    private static readonly Brush DropFill = Frozen(Color.FromArgb(0x0F, 0xFF, 0x99, 0x00));
    private static readonly Brush DropEdge = Frozen(Color.FromArgb(0x80, 0xFF, 0x99, 0x00));
    private static readonly FontFamily SuitFont = new("Segoe UI Symbol");
    private static readonly string[] Suits = { "♠", "♥", "♦", "♣" };
    private static readonly string[] Ranks = { "", "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" };
    private static ImageSource? _logo;

    private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private static ImageSource Logo => _logo ??= Load();
    private static ImageSource Load() { var b = new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png")); b.Freeze(); return b; }

    public Klondike? Game { get; private set; }
    /// <summary>Nach jedem Zug (für Zeit, Punkte, Speichern, Sieg).</summary>
    public event Action? Moved;
    /// <summary>Karten-Namen für Bildschirmleser (Pik, Herz, Karo, Kreuz).</summary>
    public string[] SuitNames { get; set; } = { "♠", "♥", "♦", "♣" };

    private readonly Dictionary<int, Border> _faces = new();
    private readonly List<(Klondike.Target T, Rect R)> _targets = new();
    private readonly List<Border> _highlights = new();
    private Border? _stockEl;
    private Klondike.Src? _src;
    private List<Border> _dragEls = new();
    private Point _start;
    private bool _moved;
    private int _flashId;
    private Brush? _flashBrush;
    private readonly DispatcherTimer _flashTimer = new();

    public SolitaireBoard()
    {
        Width = 7 * CW + 6 * Gap;
        Height = RowY + 440;
        Background = Brushes.Transparent;
        ClipToBounds = false;
        // Beim Ziehen nicht neu aufbauen: der Takt läuft weiter und räumt danach auf
        _flashTimer.Tick += (_, _) => { if (_src != null) return; _flashTimer.Stop(); _flashId = 0; _flashBrush = null; Render(); };
        LostMouseCapture += (_, _) => { if (_src != null && _moved) SnapBack(); _src = null; };
    }

    public void SetGame(Klondike g) { Game = g; Render(); }

    private static double X(int col) => col * (CW + Gap);

    public void Render()
    {
        Children.Clear(); _faces.Clear(); _targets.Clear(); _highlights.Clear();
        var g = Game; if (g == null) return;

        // Stapel
        _stockEl = g.Stock.Count > 0 ? Back(true) : Slot("↻", 26);
        _stockEl.Cursor = Cursors.Hand;
        if (_flashId == -1 && _flashBrush != null) Glow(_stockEl, _flashBrush);
        _stockEl.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (g.Draw()) Changed(); };
        Place(_stockEl, X(0), 0);

        // Ablage
        Place(Slot(""), X(1), 0);
        if (g.Waste.Count > 0) Place(FaceEl(g.Waste[^1], Klondike.Src.Waste), X(1), 0);

        // Fundamente
        for (var f = 0; f < 4; f++)
        {
            _targets.Add((new(true, f), new Rect(X(3 + f), 0, CW, CH)));
            Place(Slot(Suits[f]), X(3 + f), 0);
            if (g.Found[f].Count > 0) Place(FaceEl(g.Found[f][^1], Klondike.Src.Found(f)), X(3 + f), 0);
        }

        // Reihen
        double maxH = 440;
        for (var c = 0; c < 7; c++)
        {
            var col = g.Tab[c];
            var downs = col.Count(x => !x.Up); var ups = col.Count - downs;
            var upGap = ups > 1 ? Math.Clamp((410 - downs * 10.0) / (ups - 1), 20, 30) : 30;
            double top = 0;
            if (col.Count == 0) Place(Slot("K", 20), X(c), RowY);
            for (var i = 0; i < col.Count; i++)
            {
                var card = col[i];
                Place(card.Up ? FaceEl(card, Klondike.Src.Tab(c, i)) : Back(i == col.Count - 1), X(c), RowY + top);
                top += card.Up ? upGap : 10;
            }
            var h = (col.Count > 0 ? top - (col[^1].Up ? upGap : 10) : 0) + CH;
            maxH = Math.Max(maxH, h);
        }
        for (var c = 0; c < 7; c++) _targets.Add((new(false, c), new Rect(X(c), RowY, CW, maxH + 60)));
        Height = RowY + maxH;
    }

    private void Place(UIElement el, double x, double y) { SetLeft(el, x); SetTop(el, y); Children.Add(el); }

    private static Border Slot(string mark, double size = 30)
    {
        var tb = new TextBlock { Text = mark, FontSize = size, FontWeight = FontWeights.Bold, Foreground = SlotInk, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (mark.Length == 1 && mark != "K") tb.FontFamily = SuitFont;
        return new Border { Width = CW, Height = CH, CornerRadius = new CornerRadius(9), Background = SlotFill, BorderBrush = SlotEdge, BorderThickness = new Thickness(1), Child = tb };
    }

    private Border Back(bool logo)
    {
        var inner = new Border { Margin = new Thickness(5), CornerRadius = new CornerRadius(6), BorderBrush = BackLine, BorderThickness = new Thickness(1) };
        if (logo) inner.Child = new Image { Source = Logo, Width = 50, Opacity = 0.9, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(inner, BitmapScalingMode.HighQuality);
        return new Border { Width = CW, Height = CH, CornerRadius = new CornerRadius(9), Background = BackFill, BorderBrush = BackEdge, BorderThickness = new Thickness(1), Child = inner };
    }

    private Border FaceEl(Klondike.Card c, Klondike.Src src)
    {
        var ink = c.Red ? RedInk : BlackInk;
        var court = c.Rank >= 11;
        var corner = new StackPanel { Margin = new Thickness(9, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        corner.Children.Add(new TextBlock { Text = Ranks[c.Rank], FontSize = 22, FontWeight = FontWeights.Black, Foreground = ink, HorizontalAlignment = HorizontalAlignment.Center });
        corner.Children.Add(new TextBlock { Text = Suits[c.Suit], FontSize = 15, FontFamily = SuitFont, Foreground = ink, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -2, 0, 0) });
        var center = new TextBlock
        {
            Text = court ? Ranks[c.Rank] : Suits[c.Suit], FontSize = court ? 44 : 40, FontWeight = FontWeights.Bold, Foreground = ink,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 18, 0, 0),
        };
        if (!court) center.FontFamily = SuitFont;
        var grid = new Grid(); grid.Children.Add(corner); grid.Children.Add(center);
        var el = new Border
        {
            Width = CW, Height = CH, CornerRadius = new CornerRadius(9), Background = Face, BorderBrush = FaceEdge, BorderThickness = new Thickness(1),
            Child = grid, Cursor = Cursors.Hand, Tag = src, RenderTransform = new TranslateTransform(),
        };
        System.Windows.Automation.AutomationProperties.SetName(el, Ranks[c.Rank] + " " + SuitNames[c.Suit]);
        if (_flashId == c.Id && _flashBrush != null) Glow(el, _flashBrush);
        el.MouseLeftButtonDown += Card_Down;
        _faces[c.Id] = el;
        return el;
    }

    private static void Glow(Border el, Brush b)
    {
        el.BorderBrush = b; el.BorderThickness = new Thickness(2);
        el.Effect = new DropShadowEffect { Color = ((SolidColorBrush)b).Color, BlurRadius = 18, ShadowDepth = 0, Opacity = 0.7 };
    }

    // ---------- Ziehen und Ablegen ----------
    private void Card_Down(object sender, MouseButtonEventArgs e)
    {
        if (Game == null || sender is not Border { Tag: Klondike.Src src }) return;
        _src = src;
        _start = e.GetPosition(this);
        _moved = false;
        _dragEls = Game.Moving(src).Select(c => _faces.TryGetValue(c.Id, out var b) ? b : null).OfType<Border>().ToList();
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_src == null || Game == null || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(this);
        var d = p - _start;
        if (!_moved)
        {
            if (Math.Abs(d.X) + Math.Abs(d.Y) < 5) return;
            _moved = true;
            foreach (var el in _dragEls)
            {
                SetZIndex(el, 1000);
                el.Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 10, Direction = 270, Opacity = 0.55, Color = Colors.Black };
            }
            foreach (var (t, r) in _targets)
                if (Game.CanDrop(_src.Value, t))
                {
                    var hl = new Border { Width = CW, Height = t.Foundation ? CH : Math.Max(CH, Height - RowY), CornerRadius = new CornerRadius(9), Background = DropFill, BorderBrush = DropEdge, BorderThickness = new Thickness(1), IsHitTestVisible = false };
                    SetZIndex(hl, -1); Place(hl, r.X, r.Y); _highlights.Add(hl);
                }
            Cursor = Cursors.Hand;
        }
        foreach (var el in _dragEls) { var tt = (TranslateTransform)el.RenderTransform; tt.X = d.X; tt.Y = d.Y; }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_src == null || Game == null) return;
        var src = _src.Value; var moved = _moved; var p = e.GetPosition(this);
        _src = null;
        ReleaseMouseCapture();
        Cursor = null;
        if (!moved)
        {
            var best = Game.Best(src);
            if (best != null && Game.Drop(src, best.Value)) Changed(); else Flash(FirstId(src), Bad, 450);
            return;
        }
        // Ziel: Mitte der gezogenen Karte zählt, damit man nicht genau zielen muss
        var center = new Point(p.X, p.Y);
        foreach (var (t, r) in _targets)
            if (r.Contains(center) && Game.Drop(src, t)) { Changed(); return; }
        foreach (var (t, r) in _targets)
        {
            var near = new Rect(r.X - Gap / 2, r.Y - 20, r.Width + Gap, r.Height + 40);
            if (near.Contains(center) && Game.Drop(src, t)) { Changed(); return; }
        }
        var first = _dragEls.FirstOrDefault();
        SnapBack();
        if (first != null) { Glow(first, Bad); _flashTimer.Stop(); _flashTimer.Interval = TimeSpan.FromMilliseconds(450); _flashTimer.Start(); }
    }

    private int FirstId(Klondike.Src s) => Game?.Moving(s).FirstOrDefault().Id ?? 0;

    private void SnapBack()
    {
        foreach (var h in _highlights) Children.Remove(h);
        _highlights.Clear();
        foreach (var el in _dragEls)
        {
            var tt = (TranslateTransform)el.RenderTransform;
            var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        }
        var els = _dragEls; _dragEls = new();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        t.Tick += (_, _) => { t.Stop(); foreach (var el in els) { SetZIndex(el, 0); el.Effect = null; } };
        t.Start();
    }

    private void Changed() { _dragEls = new(); Render(); Moved?.Invoke(); }

    // ---------- Tipp und Hinweise ----------
    /// <summary>Tipp: passende Karte (oder den Stapel) kurz orange leuchten lassen.</summary>
    public void ShowHint()
    {
        if (Game == null) return;
        var s = Game.Hint();
        Flash(s == null ? -1 : FirstId(s.Value), Orange, 1600);
    }

    private void Flash(int id, Brush b, int ms)
    {
        if (id == 0) return;
        _flashId = id; _flashBrush = b;
        _flashTimer.Stop(); _flashTimer.Interval = TimeSpan.FromMilliseconds(ms); _flashTimer.Start();
        Render();
    }
}
