using System.Windows;
using System.Windows.Media;

namespace ROECommunityLauncher;

/// <summary>
/// Kleine Hilfen für die Oberfläche:
/// <list type="bullet">
/// <item><c>Ui.Radius</c>: Eckenradius für Knöpfe (Standard 5, in der Seitenleiste 0).</item>
/// <item><c>Ui.Clip</c>: schneidet Inhalt (z. B. Titelbilder) mit abgerundeten Ecken zu, damit nichts über die Rundung hinausragt.</item>
/// </list>
/// </summary>
public static class Ui
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached(
        "Radius", typeof(CornerRadius), typeof(Ui),
        new FrameworkPropertyMetadata(new CornerRadius(5), FrameworkPropertyMetadataOptions.Inherits));

    public static CornerRadius GetRadius(DependencyObject o) => (CornerRadius)o.GetValue(RadiusProperty);
    public static void SetRadius(DependencyObject o, CornerRadius v) => o.SetValue(RadiusProperty, v);

    public static readonly DependencyProperty ClipProperty = DependencyProperty.RegisterAttached(
        "Clip", typeof(double), typeof(Ui), new PropertyMetadata(0.0, OnClipChanged));

    public static double GetClip(DependencyObject o) => (double)o.GetValue(ClipProperty);
    public static void SetClip(DependencyObject o, double v) => o.SetValue(ClipProperty, v);

    private static void OnClipChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe) return;
        fe.SizeChanged -= ApplyClip;
        if ((double)e.NewValue > 0) { fe.SizeChanged += ApplyClip; Update(fe); }
        else fe.Clip = null;
    }

    private static void ApplyClip(object sender, SizeChangedEventArgs e) => Update((FrameworkElement)sender);

    private static void Update(FrameworkElement fe)
    {
        var r = GetClip(fe);
        if (fe.ActualWidth <= 0 || fe.ActualHeight <= 0) return;
        var g = new RectangleGeometry(new Rect(0, 0, fe.ActualWidth, fe.ActualHeight), r, r);
        g.Freeze();
        fe.Clip = g;
    }
}
