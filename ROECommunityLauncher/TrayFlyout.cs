using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>Ein Eintrag im Menü des Infobereichs.</summary>
public sealed record TrayAction(string Icon, string Text, Action Run, bool Enabled = true, string? Hint = null, bool Brand = false);

/// <summary>Was oben im Menü steht: Profil und kurzer Serverstand.</summary>
public sealed record TrayProfile(string Name, string Server, string Status, ImageSource? Avatar, string? Online, string? Matches, string? Friends);

/// <summary>
/// Menü beim Rechtsklick auf das Symbol im Infobereich, im Launcher-Design: Kopf mit Logo und Version, Spielerprofil mit
/// kurzem Serverstand, darunter die wichtigsten Aktionen. Schließt sich, sobald man daneben klickt.
/// </summary>
public sealed class TrayFlyout : Window
{
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    private static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromRgb(0x8C, 0x97, 0xA5)));
    private static readonly Brush Line = Freeze(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush Hover = Freeze(new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0x99, 0x00)));
    private static Brush Freeze(Brush b) { b.Freeze(); return b; }
    private bool _closing;

    public TrayFlyout(TrayProfile profile, IReadOnlyList<TrayAction?> actions)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Left = -10000; Top = -10000;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = (FontFamily)Application.Current.FindResource("AppFont"); Foreground = Brushes.White; FontSize = 13;
        FlowDirection = Loc.I.Flow;
        var orange = (Brush)Application.Current.FindResource("OrangeBrush");

        var stack = new StackPanel { Width = 300 };
        var card = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF7, 0x0E, 0x14, 0x1C)), BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Margin = new Thickness(14), Child = stack,
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 3, Opacity = 0.55, Color = Colors.Black }
        };

        // Kopf: Symbol, Name, Version
        var head = new DockPanel { Margin = new Thickness(16, 14, 16, 12) };
        // PNG statt .ico: aus der .ico nähme WPF das kleinste Bild und zöge es hoch (pixelig)
        var icon = new Image { Width = 28, Height = 28, Margin = new Thickness(0, 0, 10, 0), FlowDirection = FlowDirection.LeftToRight };   // Logo nie spiegeln (Arabisch)
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        try { icon.Source = new BitmapImage(new Uri("pack://application:,,,/Assets/app-128.png")); } catch { }
        head.Children.Add(icon);
        var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(new TextBlock { Text = "RoE Community Launcher", FontWeight = FontWeights.Black, FontSize = 14 });
        title.Children.Add(new TextBlock { Text = Loc.T("trf_version", UpdateService.Current.ToString(3)), Foreground = Muted, FontSize = 11 });
        head.Children.Add(title);
        stack.Children.Add(head);
        stack.Children.Add(new Rectangle { Height = 1, Fill = Line });

        // Profil
        var prof = new DockPanel { Margin = new Thickness(16, 12, 16, 12) };
        var av = new Grid { Width = 44, Height = 44, Margin = new Thickness(0, 0, 12, 0) };
        av.Children.Add(new Rectangle
        {
            RadiusX = 7, RadiusY = 7,
            Fill = profile.Avatar != null ? new ImageBrush(profile.Avatar) { Stretch = Stretch.UniformToFill } : new SolidColorBrush(Color.FromRgb(0x2A, 0x37, 0x46))
        });
        if (profile.Avatar == null) av.Children.Add(new TextBlock { Text = profile.Name is { Length: > 0 } n ? n[..1].ToUpperInvariant() : "?", FontWeight = FontWeights.Black, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        prof.Children.Add(av);
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        who.Children.Add(new TextBlock { Text = profile.Name is { Length: > 0 } ? profile.Name : Loc.T("trf_no_account"), FontWeight = FontWeights.Bold, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
        var st = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        st.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = profile.Name is { Length: > 0 } ? new SolidColorBrush(Color.FromRgb(0x46, 0xA7, 0x58)) : Muted, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        st.Children.Add(new TextBlock { Text = profile.Status, Foreground = Muted, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 200 });
        who.Children.Add(st);
        prof.Children.Add(who);
        stack.Children.Add(prof);

        // Kurzer Stand: Online, Matches, Freunde
        var stats = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(12, 0, 12, 12) };
        void Stat(string icon2, string? value, string label)
        {
            var b = new Border { Background = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)), CornerRadius = new CornerRadius(5), Margin = new Thickness(4, 0, 4, 0), Padding = new Thickness(8, 7, 8, 7) };
            var p = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(new TextBlock { Text = icon2, Style = (Style)Application.Current.FindResource("Icon"), FontSize = 10, Foreground = orange, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            top.Children.Add(new TextBlock { Text = value ?? "–", FontWeight = FontWeights.Black, FontSize = 15 });
            p.Children.Add(top);
            p.Children.Add(new TextBlock { Text = label, Foreground = Muted, FontSize = 10 });
            b.Child = p; stats.Children.Add(b);
        }
        Stat("", profile.Online, Loc.T("trf_online"));
        Stat("", profile.Matches, Loc.T("trf_matches"));
        Stat("", profile.Friends, Loc.T("trf_friends"));
        stack.Children.Add(stats);
        stack.Children.Add(new Rectangle { Height = 1, Fill = Line });

        // Aktionen (null = Trennlinie)
        var list = new StackPanel { Margin = new Thickness(6, 6, 6, 6) };
        foreach (var a in actions)
        {
            if (a == null) { list.Children.Add(new Rectangle { Height = 1, Fill = Line, Margin = new Thickness(8, 5, 8, 5) }); continue; }
            var row = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(10, 8, 10, 8), Background = Brushes.Transparent, Cursor = a.Enabled ? Cursors.Hand : Cursors.Arrow, Opacity = a.Enabled ? 1 : 0.45 };
            var dp = new DockPanel();
            if (a.Hint != null) { var h = new TextBlock { Text = a.Hint, Foreground = Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(h, Dock.Right); dp.Children.Add(h); }
            dp.Children.Add(new TextBlock { Text = a.Icon, Style = (Style)Application.Current.FindResource(a.Brand ? "BrandIcon" : "Icon"), FontSize = 13, Foreground = orange, Width = 22, VerticalAlignment = VerticalAlignment.Center });
            dp.Children.Add(new TextBlock { Text = a.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
            row.Child = dp;
            if (a.Enabled)
            {
                row.MouseEnter += (_, _) => row.Background = Hover;
                row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
                row.MouseLeftButtonUp += (_, _) => { CloseFlyout(); a.Run(); };
            }
            list.Children.Add(row);
        }
        stack.Children.Add(list);
        Content = card;

        Deactivated += (_, _) => CloseFlyout();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) CloseFlyout(); };
        Loaded += (_, _) => PlaceAtCursor();
    }

    private void CloseFlyout()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }

    /// <summary>Neben den Mauszeiger, ganz im sichtbaren Bereich (über der Taskleiste).</summary>
    private void PlaceAtCursor()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        double x = SystemParameters.WorkArea.Right, y = SystemParameters.WorkArea.Bottom;
        if (GetCursorPos(out var p)) { x = p.X / dpi.DpiScaleX; y = p.Y / dpi.DpiScaleY; }
        var wa = SystemParameters.WorkArea;
        Left = Math.Max(wa.Left, Math.Min(x - ActualWidth + 14, wa.Right - ActualWidth));
        Top = Math.Max(wa.Top, Math.Min(y - ActualHeight + 14, wa.Bottom - ActualHeight));
        Activate();
    }
}
