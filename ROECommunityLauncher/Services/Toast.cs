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
    private static bool _off;

    /// <summary>Beim Beenden des Launchers: offene Hinweise schließen, neue nicht mehr zeigen.</summary>
    public static void CloseAll()
    {
        _off = true;
        foreach (var w in Open.ToArray()) try { w.Close(); } catch { }
    }

    public static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x7F, 0xD6, 0xA0));

    /// <summary>Hinweis zeigen. image: Avatar (sonst Initiale), accent: Farbe der Statuszeile und der Kante links.</summary>
    public static void Show(string title, string text, string initial, Action? onClick = null, ImageSource? image = null, Brush? accent = null)
    {
        try
        {
            if (_off) return;
            if (Open.Count >= 3) Open[0].Close();
            accent ??= (Brush)Application.Current.FindResource("OrangeBrush");
            var avatar = new Grid { Width = 44, Height = 44, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            if (image != null)
                avatar.Children.Add(new Rectangle { RadiusX = 7, RadiusY = 7, Fill = new ImageBrush(image) { Stretch = Stretch.UniformToFill } });
            else
            {
                avatar.Children.Add(new Rectangle { RadiusX = 7, RadiusY = 7, Fill = new SolidColorBrush(Color.FromRgb(0x2A, 0x37, 0x46)) });
                avatar.Children.Add(new TextBlock { Text = initial, FontWeight = FontWeights.Black, FontSize = 18, Foreground = Brushes.White,
                                                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            }
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.Bold, FontSize = 16, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
            texts.Children.Add(new TextBlock { Text = text, FontSize = 14, Foreground = accent, TextWrapping = TextWrapping.Wrap, MaxHeight = 40, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
            var row = new DockPanel { Margin = new Thickness(14, 12, 14, 12) };
            DockPanel.SetDock(avatar, Dock.Left);
            row.Children.Add(avatar);
            row.Children.Add(texts);
            var inner = new Grid();
            inner.Children.Add(new Border { Width = 3, HorizontalAlignment = HorizontalAlignment.Left, Background = accent });
            inner.Children.Add(row);
            var card = new Border
            {
                Background = (Brush)Application.Current.FindResource("PanelBrush"),
                BorderBrush = (Brush)Application.Current.FindResource("ButtonLineBrush"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4), Child = inner, Cursor = Cursors.Hand, Margin = new Thickness(10),
                FlowDirection = Loc.I.Flow,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.5, Color = Colors.Black }
            };
            var w = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                ShowInTaskbar = false, ShowActivated = false, Topmost = true, ResizeMode = ResizeMode.NoResize,
                Width = 360, SizeToContent = SizeToContent.Height, Content = card, Opacity = 0, Focusable = false,
                FontFamily = (FontFamily)Application.Current.FindResource("AppFont")
            };
            card.MouseLeftButtonUp += (_, _) => { w.Close(); onClick?.Invoke(); };
            w.Closed += (_, _) => { Open.Remove(w); Arrange(); };
            Open.Add(w);
            w.Show();
            Arrange();
            // sanft von unten einblenden
            var slide = new TranslateTransform(0, 18);
            card.RenderTransform = slide;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            w.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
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
        double bottom = area.Bottom - 2;
        for (int i = Open.Count - 1; i >= 0; i--)
        {
            var w = Open[i];
            w.UpdateLayout();
            var h = w.ActualHeight > 0 ? w.ActualHeight : 70;
            w.Left = area.Right - w.Width - 2;
            w.Top = bottom - h;
            bottom -= h - 4;
        }
    }
}
