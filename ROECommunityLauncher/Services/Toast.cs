using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Kleine Hinweis-Kärtchen unten rechts über der Uhr (wie bei Steam): erscheinen ohne Ton und ohne den Fokus zu nehmen,
/// verschwinden nach 6 Sekunden. Höchstens drei gleichzeitig, das älteste weicht.
/// </summary>
public static class Toast
{
    private static readonly List<Window> Open = new();

    public static void Show(string title, string text, string initial, Action? onClick = null)
    {
        try
        {
            if (Open.Count >= 3) Open[0].Close();
            var orange = (Brush)Application.Current.FindResource("OrangeBrush");
            var avatar = new Grid { Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            avatar.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromRgb(0x2A, 0x37, 0x46)) });
            avatar.Children.Add(new TextBlock
            {
                Text = initial, FontWeight = FontWeights.Black, FontSize = 15, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            });
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.Bold, FontSize = 13, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
            texts.Children.Add(new TextBlock { Text = text, FontSize = 12, Foreground = orange, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            var row = new DockPanel();
            DockPanel.SetDock(avatar, Dock.Left);
            row.Children.Add(avatar);
            row.Children.Add(texts);
            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0B, 0x11, 0x18)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0x99, 0x00)), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 12, 14, 12), Child = row, Cursor = Cursors.Hand,
                FlowDirection = Loc.I.Flow
            };
            var w = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                ShowInTaskbar = false, ShowActivated = false, Topmost = true, ResizeMode = ResizeMode.NoResize,
                Width = 320, SizeToContent = SizeToContent.Height, Content = card, Opacity = 0, Focusable = false
            };
            card.MouseLeftButtonUp += (_, _) => { w.Close(); onClick?.Invoke(); };
            w.Closed += (_, _) => { Open.Remove(w); Arrange(); };
            Open.Add(w);
            w.Show();
            Arrange();
            w.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (w.IsMouseOver) { timer.Start(); return; }   // solange die Maus darauf liegt, bleibt es stehen
                var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
                fade.Completed += (_, _) => w.Close();
                w.BeginAnimation(UIElement.OpacityProperty, fade);
            };
            timer.Start();
        }
        catch (Exception ex) { Log.Write("toast: " + ex.Message); }
    }

    /// <summary>Kärtchen von unten nach oben stapeln, über der Taskleiste.</summary>
    private static void Arrange()
    {
        var area = SystemParameters.WorkArea;
        double bottom = area.Bottom - 12;
        for (int i = Open.Count - 1; i >= 0; i--)
        {
            var w = Open[i];
            w.UpdateLayout();
            var h = w.ActualHeight > 0 ? w.ActualHeight : 70;
            w.Left = area.Right - w.Width - 12;
            w.Top = bottom - h;
            bottom -= h + 8;
        }
    }
}
