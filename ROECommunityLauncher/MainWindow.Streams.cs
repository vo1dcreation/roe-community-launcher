using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>Twitch-Livestreams: vier auf der Spielen-Seite (meiste Zuschauer zuerst), alle auf der Seite „Streams“.</summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _streamTimer = new() { Interval = TimeSpan.FromSeconds(150) };
    private List<LiveStream> _streams = new();
    private DateTime? _streamsAt;
    private bool _streamsLoading;

    private void InitStreams()
    {
        var url = StreamService.FeedUrl(_cfg.SupportUrl);
        StreamsNav.Visibility = url != null ? Visibility.Visible : Visibility.Collapsed;
        _streamTimer.Tick += async (_, _) => await RefreshStreamsAsync();
        if (url == null) return;
        _streamTimer.Start();
        OnReady(async () => await RefreshStreamsAsync());
    }

    /// <summary>Community-Funktionen zur Laufzeit ein- oder ausgeschaltet: Menüpunkt, Zeitgeber, Leiste und Zähler nachziehen.</summary>
    private void ApplyStreamsEnabled()
    {
        var on = StreamService.FeedUrl(_cfg.SupportUrl) != null;
        StreamsNav.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on)
        {
            if (!_streamTimer.IsEnabled) { _streamTimer.Start(); _ = RefreshStreamsAsync(force: true); }
            return;
        }
        _streamTimer.Stop();
        _streams = new();
        _streamsAt = null;
        RenderStreams();
        if (_page == "streams") ShowPage("play");
    }

    private async Task RefreshStreamsAsync(bool force = false)
    {
        var url = StreamService.FeedUrl(_cfg.SupportUrl);
        if (url == null || _streamsLoading) return;
        if (!force && (WindowState == WindowState.Minimized || !IsVisible)) return;   // minimiert oder im Infobereich: nichts abfragen
        _streamsLoading = true;
        try
        {
            var list = await StreamService.FetchAsync(url, user: force);
            if (StreamService.FeedUrl(_cfg.SupportUrl) == null) return;   // währenddessen ausgeschaltet
            if (list == null) { RenderStreams(); return; }
            _streams = list;
            _streamsAt = DateTime.Now;
            RenderStreams();
            // Vorschaubilder nachladen (zuerst die sichtbaren vier)
            foreach (var s in _streams.Take(30))
                s.Thumb = await StreamService.LoadThumbAsync(s.ThumbUrl);
        }
        finally { _streamsLoading = false; }
    }

    private void RenderStreams()
    {
        var live = _streams.Count;
        StreamStrip.ItemsSource = _streams.Take(4).ToList();
        StreamStripPanel.Visibility = live > 0 ? Visibility.Visible : Visibility.Collapsed;
        StreamGrid.ItemsSource = _streams.ToList();
        StreamsEmpty.Text = Loc.T("streams_none");
        StreamsEmpty.Visibility = live == 0 ? Visibility.Visible : Visibility.Collapsed;
        StreamsUpdated.Text = _streamsAt is { } at ? Loc.T("streams_updated", at.ToString("t")) : "";
        StreamsBadge.Visibility = live > 0 ? Visibility.Visible : Visibility.Collapsed;
        StreamsBadgeText.Text = live > 99 ? "99+" : live.ToString();
    }

    private async void StreamsNav_Click(object sender, RoutedEventArgs e)
    {
        ShowPage("streams");
        RenderStreams();
        if (_streamsAt == null || DateTime.Now - _streamsAt > TimeSpan.FromSeconds(60)) await RefreshStreamsAsync(force: true);
    }

    private async void StreamsRefresh_Click(object sender, RoutedEventArgs e)
    {
        StreamsRefreshButton.IsEnabled = false;
        try { await RefreshStreamsAsync(force: true); }
        finally { StreamsRefreshButton.IsEnabled = true; }
    }

    /// <summary>Stream im Browser öffnen – nur twitch.tv-Adressen.</summary>
    private void StreamTile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string url } && Regex.IsMatch(url, "^https://www\\.twitch\\.tv/[a-z0-9_]{2,25}$"))
            OpenUrl(url);
    }
}
