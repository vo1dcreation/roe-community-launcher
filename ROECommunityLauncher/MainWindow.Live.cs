using System.Windows;
using System.Windows.Threading;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Live-Matches des ausgewählten Servers über seine öffentliche Schnittstelle: je Region laufende Matches,
/// Räume, die sich füllen, und wer gerade sucht. Abgefragt wird nur, was man sieht: die Live-Seite alle 5 s,
/// die kurze Zeile auf der Spielen-Seite alle 30 s; minimiert oder während des Spiels gar nicht.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _liveTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private DateTime _liveAt = DateTime.MinValue;
    private bool _liveLoading;
    private bool? _liveAvailable;   // null = noch nicht gefragt

    private void InitLive()
    {
        _liveTimer.Tick += async (_, _) => await RefreshLiveAsync(false);
        _liveTimer.Start();
        ServerBox.SelectionChanged += (_, _) => { _liveAvailable = null; _liveAt = DateTime.MinValue; LiveLink.Visibility = Visibility.Collapsed; UpdateLiveNav(); };
        Loaded += (_, _) => UpdateLiveNav();
    }

    private void UpdateLiveNav() =>
        LiveNav.Visibility = LeaderboardService.Base(SelectedServer?.Address) != null && _liveAvailable != false ? Visibility.Visible : Visibility.Collapsed;

    private void OnLivePageShown(bool shown)
    {
        if (shown) _ = RefreshLiveAsync(true);
    }

    private async void LiveNav_Click(object sender, RoutedEventArgs e)
    {
        ShowPage("live");
        await RefreshLiveAsync(true);
    }

    private async Task RefreshLiveAsync(bool force)
    {
        var b = LeaderboardService.Base(SelectedServer?.Address);
        if (b == null || _liveLoading || WindowState == WindowState.Minimized || !IsVisible || _gameRunning) return;
        bool onLive = LivePage.Visibility == Visibility.Visible, onPlay = PlayPage.Visibility == Visibility.Visible;
        if (!onLive && !onPlay) return;
        var every = onLive ? TimeSpan.FromSeconds(5) : TimeSpan.FromSeconds(30);
        if (!force && DateTime.UtcNow - _liveAt < every - TimeSpan.FromMilliseconds(500)) return;
        _liveLoading = true;
        try
        {
            _liveAt = DateTime.UtcNow;
            var state = await LeaderboardService.MatchesAsync(b);
            _liveAvailable = state != null;
            UpdateLiveNav();
            if (state == null)
            {
                LiveLink.Visibility = Visibility.Collapsed;
                LiveRegions.ItemsSource = null;
                LiveEmpty.Text = Loc.T("live_none"); LiveEmpty.Visibility = Visibility.Visible;
                return;
            }
            LiveLinkText.Text = Loc.T("live_link", state.MatchCount, state.Searching);
            LiveLink.Visibility = Visibility.Visible;
            LiveIntro.Text = Loc.T("live_intro", state.PlayersOnline);
            LiveUpdated.Text = state.Updated is { } u ? Loc.T("live_updated", u.ToLocalTime().ToString("T")) : "";
            LiveRegions.ItemsSource = state.Regions;
            LiveEmpty.Text = state.Running ? Loc.T("live_empty") : Loc.T("live_stopped");
            LiveEmpty.Visibility = !state.Running || state.Regions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { _liveLoading = false; }
    }
}
