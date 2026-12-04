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
    private bool _busy;

    public AvatarWindow(Window owner, AvatarService av, string server, string name, string token)
    {
        InitializeComponent();
        Owner = owner;
        _av = av; _server = server; _name = name; _token = token;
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
        var (_, linked) = _av.Choice(_server, _name);
        DiscordBox.Visibility = _av.DiscordAvailable || linked ? Visibility.Visible : Visibility.Collapsed;
        DiscordButton.Content = Loc.T(linked ? (_current == "discord" ? "av_discord_active" : "av_discord_use") : "av_discord_link");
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
        if (_busy) return;
        _busy = true;
        try
        {
            var (url, err) = await _av.DiscordStartAsync(_server, _name, _token);
            if (url == null) { State(err); return; }
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { State(Loc.T("av_err")); return; }
            State(Loc.T("av_discord_wait"));
            // Rückkehr aus dem Browser abwarten: bis zu 3 Minuten alle 4 Sekunden nachsehen
            for (int i = 0; i < 45 && IsVisible; i++)
            {
                await Task.Delay(4000);
                _av.Refresh(_server, _name);
                await Task.Delay(800);
                if (_av.Choice(_server, _name).DiscordLinked) { State(""); _current = _av.Choice(_server, _name).Id; Render(); return; }
            }
        }
        finally { _busy = false; }
    }

    private async void DiscordUnlink_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        try { var err = await _av.DiscordUnlinkAsync(_server, _name, _token); State(err); }
        finally { _busy = false; }
    }
}
