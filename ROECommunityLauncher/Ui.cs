using System.Windows;
using System.Windows.Media;

namespace ROECommunityLauncher;

/// <summary>
/// Kleine Hilfen für die Oberfläche:
/// <list type="bullet">
/// <item><c>Ui.Radius</c>: Eckenradius für Knöpfe (Standard 5).</item>
/// <item><c>Ui.Clip</c>: schneidet Inhalt (z. B. Titelbilder) mit abgerundeten Ecken zu, damit nichts über die Rundung hinausragt.</item>
/// <item><c>Ui.UpperText</c>: setzt den Text eines TextBlocks in Großbuchstaben, auch nach einem Sprachwechsel.</item>
/// </list>
/// </summary>
public static class Ui
{
    public static readonly DependencyProperty UpperTextProperty = DependencyProperty.RegisterAttached(
        "UpperText", typeof(string), typeof(Ui), new PropertyMetadata(null, (d, e) =>
        {
            if (d is System.Windows.Controls.TextBlock t) t.Text = (e.NewValue as string)?.ToUpper(MainWindow.UiCulture) ?? "";
        }));

    public static string? GetUpperText(DependencyObject o) => (string?)o.GetValue(UpperTextProperty);
    public static void SetUpperText(DependencyObject o, string? v) => o.SetValue(UpperTextProperty, v);

    /// <summary>Knopftext bleibt, wie er ist (Namen von Personen, Chat-Kanäle, Sprachen).</summary>
    public static readonly DependencyProperty KeepCaseProperty = DependencyProperty.RegisterAttached(
        "KeepCase", typeof(bool), typeof(Ui), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetKeepCase(DependencyObject o) => (bool)o.GetValue(KeepCaseProperty);
    public static void SetKeepCase(DependencyObject o, bool v) => o.SetValue(KeepCaseProperty, v);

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

/// <summary>Großbuchstaben für Knopftexte: Werte sind Text und <c>Ui.KeepCase</c>.</summary>
public sealed class UpperCaseConverter : System.Windows.Data.IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        var text = values[0] as string ?? "";
        return values[1] is true ? text : text.ToUpper(MainWindow.UiCulture);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Vorlage nur für reine Textinhalte; alles andere (Symbole, Panels) zeigt WPF wie gewohnt.</summary>
public sealed class StringTemplateSelector : System.Windows.Controls.DataTemplateSelector
{
    public DataTemplate? Template { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container) => item is string ? Template : null;
}
