using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>Dialog im Launcher-Design. Ersetzt die Windows-MessageBox (gleiche Aufrufform über <see cref="Dlg"/>).</summary>
public partial class DialogWindow : Window
{
    private readonly MessageBoxButton _buttons;
    private readonly MessageBoxResult _default;
    public MessageBoxResult Result { get; private set; }

    public DialogWindow(Window? owner, string text, string title, MessageBoxButton buttons, MessageBoxImage image, MessageBoxResult defaultResult)
    {
        InitializeComponent();
        MaxHeight = Math.Min(MaxHeight, SystemParameters.WorkArea.Height - 16);
        if (owner != null && owner.IsLoaded) Owner = owner; else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        _buttons = buttons;
        TitleText.Text = title;
        Body.Text = text;

        var (glyph, color) = image switch
        {
            MessageBoxImage.Error => ("✕", Color.FromRgb(0xE0, 0x6C, 0x6C)),
            MessageBoxImage.Information => ("i", Color.FromRgb(0x8F, 0xB8, 0xE8)),
            MessageBoxImage.Question => ("?", Color.FromRgb(0xFF, 0x99, 0x00)),
            _ => ("!", Color.FromRgb(0xFF, 0x99, 0x00))
        };
        Glyph.Text = glyph;
        var brush = new SolidColorBrush(color); brush.Freeze();
        GlyphBox.Background = brush;
        AccentBar.Background = brush;

        var yesNo = buttons is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel;
        PrimaryButton.Content = (yesNo ? Loc.T("dlg_yes") : Loc.T("btn_ok")).ToUpper(MainWindow.UiCulture);
        SecondaryButton.Content = (yesNo ? Loc.T("dlg_no") : Loc.T("btn_cancel")).ToUpper(MainWindow.UiCulture);
        SecondaryButton.Visibility = buttons == MessageBoxButton.OK ? Visibility.Collapsed : Visibility.Visible;
        CancelButton.Content = Loc.T("btn_cancel").ToUpper(MainWindow.UiCulture);
        CancelButton.Visibility = buttons == MessageBoxButton.YesNoCancel ? Visibility.Visible : Visibility.Collapsed;
        _default = defaultResult;
        // Bei drei Knöpfen heißt Schließen/Escape immer Abbrechen, nie "Nein"
        Result = buttons == MessageBoxButton.OK ? MessageBoxResult.OK : buttons == MessageBoxButton.YesNo ? MessageBoxResult.No : MessageBoxResult.Cancel;

        SourceInitialized += (_, _) => { if (WindowFrame.Apply(this)) FrameBorder.BorderThickness = new Thickness(0); };
        Loaded += (_, _) => DefaultButton.Focus();
        PreviewKeyDown += OnKey;
    }

    private System.Windows.Controls.Button DefaultButton =>
        _default == MessageBoxResult.Cancel && CancelButton.IsVisible ? CancelButton
        : _default is MessageBoxResult.No or MessageBoxResult.Cancel && SecondaryButton.IsVisible ? SecondaryButton : PrimaryButton;

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        else if (e.Key == Key.Enter && Keyboard.FocusedElement is not System.Windows.Controls.Button)
        {
            var button = DefaultButton;
            if (button == CancelButton) Close(); else if (button == SecondaryButton) Secondary_Click(this, e); else Primary_Click(this, e);
            e.Handled = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void Primary_Click(object sender, RoutedEventArgs e)
    {
        Result = _buttons is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel ? MessageBoxResult.Yes : MessageBoxResult.OK;
        Close();
    }

    private void Secondary_Click(object sender, RoutedEventArgs e)
    {
        Result = _buttons is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel ? MessageBoxResult.No : MessageBoxResult.Cancel;
        Close();
    }
}

/// <summary>Drop-in-Ersatz für MessageBox.Show im Launcher-Design.</summary>
public static class Dlg
{
    public static MessageBoxResult Show(Window? owner, string text, string title, MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.Information, MessageBoxResult defaultResult = MessageBoxResult.None,
        string? yesText = null, string? noText = null)
    {
        if (UiTestMode.Active) return UiTestMode.BlockedDialog(title, text, buttons, defaultResult);   // Testmodus: nie blockieren
        try
        {
            var d = new DialogWindow(owner, text, title, buttons, image, defaultResult);
            if (!string.IsNullOrEmpty(yesText)) d.PrimaryButton.Content = yesText.ToUpper(MainWindow.UiCulture);
            if (!string.IsNullOrEmpty(noText)) d.SecondaryButton.Content = noText.ToUpper(MainWindow.UiCulture);
            d.ShowDialog();
            return d.Result;
        }
        catch (Exception ex)
        {
            // Fallback, falls ein Dialog nicht erzeugt werden kann (z. B. beim Beenden)
            Log.Write("dialog: " + ex.Message);
            return owner != null ? MessageBox.Show(owner, text, title, buttons, image, defaultResult) : MessageBox.Show(text, title, buttons, image, defaultResult);
        }
    }

    public static MessageBoxResult Show(string text, string title, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.Information)
        => Show(null, text, title, buttons, image);
}
