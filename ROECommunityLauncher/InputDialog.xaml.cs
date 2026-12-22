using System.Windows;
using System.Windows.Input;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

public partial class InputDialog : Window
{
    public string Value => Box.Text.Trim();

    public InputDialog(Window? owner, string prompt, string? problem = null, string initial = "")
    {
        InitializeComponent();
        SourceInitialized += (_, _) => { if (WindowFrame.Apply(this)) FrameBorder.BorderThickness = new Thickness(0); };
        if (owner != null) Owner = owner;
        PromptText.Text = prompt;
        if (!string.IsNullOrEmpty(problem)) { ProblemText.Text = problem; ProblemText.Visibility = Visibility.Visible; }
        Box.Text = initial;
        Loaded += (_, _) => { Box.Focus(); Box.SelectAll(); };
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (Value == "") return;
        DialogResult = true;
    }

    private void Box_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Ok_Click(sender, e);
    }

    public static string? Ask(Window? owner, string prompt, string? problem = null, string initial = "")
    {
        if (UiTestMode.Active) { UiTestMode.BlockedDialog("input", prompt); return null; }   // Testmodus: nie blockieren (null = abgebrochen)
        var dlg = new InputDialog(owner, prompt, problem, initial);
        return dlg.ShowDialog() == true ? dlg.Value : null;
    }
}
