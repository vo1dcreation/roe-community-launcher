using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>Eigenen Avatar wählen: eingebaute Bilder, automatisch oder Discord-Bild.</summary>
public partial class AvatarWindow : Window
{
    private readonly AvatarService _av;
    private readonly string _server, _name, _token;
    private string _current;
    private bool _busy, _discordWaiting;
    private readonly HashSet<string> _owned;

    public AvatarWindow(Window owner, AvatarService av, string server, string name, string token, IEnumerable<string>? owned = null)
    {
        InitializeComponent();
        Owner = owner;
        _av = av; _server = server; _name = name; _token = token;
        _owned = new HashSet<string>(owned ?? Array.Empty<string>());
        _current = av.Choice(server, name).Id;
        IntroText.Text = Loc.T("av_intro", name);
        Render();
        av.Changed += OnChanged;
        Closed += (_, _) => av.Changed -= OnChanged;
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) try { DragMove(); } catch { } };
    }

    private void OnChanged() => Dispatcher.BeginInvoke(() => { _current = _av.Choice(_server, _name).Id; Render(); });

    private void Render()
    {
        GridHost.Children.Clear();
        var selected = _current == "" ? AvatarService.AutoId(_name) : _current;
        foreach (var id in AvatarService.Ids)
        {
            var on = id == selected && _current != "discord";
            var img = new Rectangle { Width = 72, Height = 72, RadiusX = 10, RadiusY = 10, Fill = new ImageBrush(AvatarService.Image(id)) { Stretch = Stretch.UniformToFill } };
            var ring = new Rectangle { Width = 82, Height = 82, RadiusX = 13, RadiusY = 13, StrokeThickness = 3, Stroke = on ? (Brush)FindResource("OrangeBrush") : Brushes.Transparent };
            var g = new Grid { Width = 84, Height = 84 };
            g.Children.Add(ring); g.Children.Add(img);
            var b = new Button { Content = g, Style = (Style)FindResource("SpRow"), Margin = new Thickness(5), Padding = new Thickness(0),
                                 ToolTip = Loc.T("avn_" + id) + (id == AvatarService.AutoId(_name) && _current == "" ? "  ·  " + Loc.T("av_auto") : "") };
            System.Windows.Automation.AutomationProperties.SetName(b, Loc.T("avn_" + id));
            b.Click += async (_, _) => await SetAsync(id);
            GridHost.Children.Add(b);
        }
        // Exklusive Avatare: freigeschaltete wählbar, die anderen ausgegraut mit Hinweis, wie man sie bekommt
        ExclusiveHost.Children.Clear();
        foreach (var r in RewardService.Avatars)
        {
            var owned = _owned.Contains(r.Id) || _current == r.Id;
            var on = r.Id == _current;
            var img = new Rectangle { Width = 72, Height = 72, RadiusX = 10, RadiusY = 10, Opacity = owned ? 1 : 0.3,
                                      Fill = RewardService.Image(r.Id) is { } src ? new ImageBrush(src) { Stretch = Stretch.UniformToFill } : new SolidColorBrush(Color.FromRgb(0x1A, 0x22, 0x2C)) };
            var ring = new Rectangle { Width = 82, Height = 82, RadiusX = 13, RadiusY = 13, StrokeThickness = 3, Stroke = on ? (Brush)FindResource("OrangeBrush") : Brushes.Transparent };
            var g = new Grid { Width = 84, Height = 84 };
            g.Children.Add(ring); g.Children.Add(img);
            if (!owned) g.Children.Add(new TextBlock { Text = "\uf023", Style = (Style)FindResource("Icon"), FontSize = 18, Margin = new Thickness(0),
                                                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            var tip = r.Title + "\n" + (owned ? Loc.T("rw_unlocked") : Loc.T("rw_locked", r.Hint));
            var b = new Button { Content = g, Style = (Style)FindResource("SpRow"), Margin = new Thickness(5), Padding = new Thickness(0), ToolTip = tip,
                                 Cursor = owned ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow };
            System.Windows.Automation.AutomationProperties.SetName(b, r.Title);
            var id = r.Id;
            if (owned) b.Click += async (_, _) => await SetAsync(id);
            ExclusiveHost.Children.Add(b);
        }
        ExclusiveLabel.Visibility = ExclusiveHost.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var (_, linked) = _av.Choice(_server, _name);
        DiscordBox.Visibility = _av.DiscordAvailable || linked ? Visibility.Visible : Visibility.Collapsed;
        DiscordButton.Content = Loc.T(linked ? (_current == "discord" ? "av_discord_active" : "av_discord_use") : "av_discord_link").ToUpper(MainWindow.UiCulture);
        DiscordButton.IsEnabled = !(linked && _current == "discord");
        DiscordUnlinkButton.Visibility = linked ? Visibility.Visible : Visibility.Collapsed;
    }

    private void State(string text)
    {
        StateText.Text = text;
        StateText.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task SetAsync(string id)
    {
        if (_busy) return;
        _busy = true;
        State("");
        try
        {
            var err = await _av.SetAsync(_server, _name, _token, id);
            if (err != "") State(err); else { _current = id; Render(); }
        }
        finally { _busy = false; }
    }

    private async void Auto_Click(object sender, RoutedEventArgs e) => await SetAsync("");

    private async void Discord_Click(object sender, RoutedEventArgs e)
    {
        var (_, linked) = _av.Choice(_server, _name);
        if (linked) { await SetAsync("discord"); return; }
        if (_busy || _discordWaiting) return;
        _busy = _discordWaiting = true;
        var holding = true;
        try
        {
            var (url, err) = await _av.DiscordStartAsync(_server, _name, _token);
            if (url == null) { State(err); return; }
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { State(Loc.T("av_err")); return; }
            State(Loc.T("av_discord_wait"));
            // Rückkehr aus dem Browser abwarten: bis zu 3 Minuten alle 4 Sekunden nachsehen
            _busy = holding = false;   // wer die Anmeldung abbricht, kann trotzdem weiter Avatare wählen
            for (int i = 0; i < 45 && IsVisible; i++)
            {
                await Task.Delay(4000);
                if (!IsVisible) return;
                _av.Refresh(_server, _name);
                await Task.Delay(800);
                if (_av.Choice(_server, _name).DiscordLinked) { State(""); _current = _av.Choice(_server, _name).Id; Render(); return; }
            }
        }
        finally { if (holding) _busy = false; _discordWaiting = false; }
    }

    private async void DiscordUnlink_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        try { var err = await _av.DiscordUnlinkAsync(_server, _name, _token); State(err); }
        finally { _busy = false; }
    }
}
