using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace ROECommunityLauncher.Games;

/// <summary>
/// Minesweeper-Feld im RoE-Stil: verdeckte Felder als taktische HUD-Kacheln mit kleinem Lawinen-Berg, Flaggen und
/// Warnungen in Orange. Linksklick deckt auf (auf einer Zahl: Nachbarn), Rechtsklick setzt oder entfernt eine Flagge.
/// </summary>
public sealed class MinesBoard : Canvas
{
    private const double Gap = 3;
    private static readonly Brush TileTop = Frozen(0x21, 0x2C, 0x39), TileBottom = Frozen(0x17, 0x20, 0x2B);
    private static readonly Brush TileEdge = Frozen(0x2E, 0x3A, 0x48), HoverEdge = Frozen(0xFF, 0x99, 0x00, 0x99);
    private static readonly Brush OpenFill = Frozen(0x0B, 0x12, 0x19), OpenEdge = Frozen(0xFF, 0xFF, 0xFF, 0x12);
    private static readonly Brush Mountain = Frozen(0x4B, 0x59, 0x69), Snow = Frozen(0x8A, 0x99, 0xA9);
    private static readonly Brush Orange = Frozen(0xFF, 0x99, 0x00), Ink = Frozen(0x0A, 0x0F, 0x16), MineFill = Frozen(0x2A, 0x1C, 0x14);
    private static readonly Brush TileGradient = Gradient();
    private static readonly Brush[] NumberInk =
    {
        Brushes.Transparent, Frozen(0x8F, 0xB8, 0xE8), Frozen(0x7F, 0xD6, 0xA0), Frozen(0xFF, 0x99, 0x00), Frozen(0xE5, 0x48, 0x4D),
        Frozen(0xC7, 0x7D, 0xFF), Frozen(0x4E, 0xD1, 0xD1), Frozen(0xE8, 0xED, 0xF2), Frozen(0x8C, 0x97, 0xA5),
    };
    private static readonly Geometry PeakGeo = Freeze(Geometry.Parse("M0,16 L8,5 L11.5,9.5 L16,2 L24,16 Z"));
    private static readonly Geometry SnowGeo = Freeze(Geometry.Parse("M16,2 L13.4,6.3 L15,5.5 L16.3,6.8 L17.6,5.4 L19,6.6 Z M8,5 L6.3,7.3 L7.6,6.8 L8.7,7.8 L9.8,7 Z"));
    private static readonly Geometry FlagGeo = Freeze(Geometry.Parse("M6,3 L19,7.5 L6,12 Z"));
    private static readonly Geometry PoleGeo = Freeze(Geometry.Parse("M5,2 L7,2 L7,22 L5,22 Z M3,21 L11,21 L11,23 L3,23 Z"));

    private static SolidColorBrush Frozen(byte r, byte g, byte b, byte a = 0xFF) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
    private static Geometry Freeze(Geometry g) { g.Freeze(); return g; }
    private static Brush Gradient() { var b = new LinearGradientBrush(((SolidColorBrush)TileTop).Color, ((SolidColorBrush)TileBottom).Color, 90); b.Freeze(); return b; }

    public Minesweeper? Game { get; private set; }
    public event Action? Changed;
    private Border[,] _cells = new Border[0, 0];
    private double _size;

    public MinesBoard() { Background = Brushes.Transparent; }

    public void SetGame(Minesweeper g)
    {
        Game = g;
        _size = g.W >= 30 ? 26 : g.W >= 16 ? 30 : 38;
        Children.Clear();
        _cells = new Border[g.W, g.H];
        for (var x = 0; x < g.W; x++)
            for (var y = 0; y < g.H; y++)
            {
                var b = new Border { Width = _size, Height = _size, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Tag = (x, y), Cursor = Cursors.Hand };
                b.MouseLeftButtonUp += Cell_Left;
                b.MouseRightButtonUp += Cell_Right;
                b.MouseEnter += (_, _) => Hover(b, true);
                b.MouseLeave += (_, _) => Hover(b, false);
                SetLeft(b, x * (_size + Gap)); SetTop(b, y * (_size + Gap));
                Children.Add(b);
                _cells[x, y] = b;
            }
        Width = g.W * (_size + Gap) - Gap;
        Height = g.H * (_size + Gap) - Gap;
        Refresh();
    }

    private void Hover(Border b, bool on)
    {
        if (Game == null || b.Tag is not (int x, int y) || Game.Over) return;
        if (Game.State(x, y) == Minesweeper.Cell.Covered) b.BorderBrush = on ? HoverEdge : TileEdge;
    }

    private void Cell_Left(object sender, MouseButtonEventArgs e)
    {
        if (Game == null || sender is not Border { Tag: (int x, int y) }) return;
        e.Handled = true;
        if (Game.Open(x, y)) { Refresh(); Changed?.Invoke(); }
    }

    private void Cell_Right(object sender, MouseButtonEventArgs e)
    {
        if (Game == null || sender is not Border { Tag: (int x, int y) }) return;
        e.Handled = true;
        if (Game.State(x, y) == Minesweeper.Cell.Open) { if (Game.Open(x, y)) { Refresh(); Changed?.Invoke(); } return; }
        if (Game.ToggleFlag(x, y)) { Refresh(); Changed?.Invoke(); }
    }

    public void Refresh()
    {
        var g = Game; if (g == null) return;
        for (var x = 0; x < g.W; x++)
            for (var y = 0; y < g.H; y++)
                Paint(_cells[x, y], g, x, y);
    }

    private void Paint(Border b, Minesweeper g, int x, int y)
    {
        var st = g.State(x, y);
        var mine = g.Started && g.IsMine(x, y);
        b.Cursor = g.Over || st == Minesweeper.Cell.Open && g.Near(x, y) == 0 ? Cursors.Arrow : Cursors.Hand;
        if (st == Minesweeper.Cell.Open && mine)
        {
            // Ausgelöste Mine: orange Warnung
            b.Background = Orange; b.BorderBrush = Orange;
            b.Child = new TextBlock { Text = "!", FontWeight = FontWeights.Black, FontSize = _size * 0.62, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return;
        }
        if (st == Minesweeper.Cell.Open)
        {
            b.Background = OpenFill; b.BorderBrush = OpenEdge;
            var n = g.Near(x, y);
            b.Child = n == 0 ? null : new TextBlock { Text = n.ToString(), FontWeight = FontWeights.Black, FontSize = _size * 0.52, Foreground = NumberInk[n], HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return;
        }
        if (g.Lost && mine && st != Minesweeper.Cell.Flag)
        {
            // Nach dem Verlieren: übrige Minen zeigen
            b.Background = MineFill; b.BorderBrush = Frozen(0xFF, 0x99, 0x00, 0x55);
            b.Child = MineIcon();
            return;
        }
        b.Background = TileGradient;
        if (st == Minesweeper.Cell.Flag)
        {
            var wrong = g.Lost && !mine;
            b.BorderBrush = wrong ? Frozen(0xE5, 0x48, 0x4D) : Frozen(0xFF, 0x99, 0x00, 0xB3);
            b.Child = wrong
                ? new TextBlock { Text = "✕", FontWeight = FontWeights.Bold, FontSize = _size * 0.5, Foreground = Frozen(0xE5, 0x48, 0x4D), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                : FlagIcon();
            return;
        }
        b.BorderBrush = TileEdge;
        b.Child = PeakIcon();
    }

    private FrameworkElement PeakIcon()
    {
        var c = new Canvas { Width = 24, Height = 16 };
        c.Children.Add(new Path { Data = PeakGeo, Fill = Mountain });
        c.Children.Add(new Path { Data = SnowGeo, Fill = Snow });
        return new Viewbox { Width = _size * 0.5, Child = c, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    }

    private FrameworkElement FlagIcon()
    {
        var c = new Canvas { Width = 24, Height = 24 };
        c.Children.Add(new Path { Data = PoleGeo, Fill = Frozen(0xC9, 0xD3, 0xDD) });
        c.Children.Add(new Path { Data = FlagGeo, Fill = Orange });
        return new Viewbox { Width = _size * 0.56, Child = c, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    }

    private FrameworkElement MineIcon()
    {
        var c = new Canvas { Width = 24, Height = 24 };
        var spikes = new Path { Data = Geometry.Parse("M12,1 L12,23 M1,12 L23,12 M4.2,4.2 L19.8,19.8 M19.8,4.2 L4.2,19.8"), Stroke = Frozen(0xC9, 0xD3, 0xDD), StrokeThickness = 2 };
        var body = new Ellipse { Width = 14, Height = 14, Fill = Frozen(0x0A, 0x0F, 0x16), Stroke = Orange, StrokeThickness = 1.5 };
        SetLeft(body, 5); SetTop(body, 5);
        c.Children.Add(spikes); c.Children.Add(body);
        return new Viewbox { Width = _size * 0.6, Child = c, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    }
}
