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
    private LiveState? _liveState;
    private string _liveRegion = "", _liveCategory = "matches";

    private void InitLive()
    {
        _liveTimer.Tick += async (_, _) => await RefreshLiveAsync(false);
        _liveTimer.Start();
        InitHours();
        ServerBox.SelectionChanged += (_, _) =>
        {
            _liveAvailable = null; _liveAt = DateTime.MinValue; _liveState = null;
            LiveLink.Visibility = Visibility.Collapsed; UpdateLiveNav(); RefreshRegionRows(); RenderHours();
            RefreshLiveSoon();
        };
        // Sofort laden, sobald das Fenster sichtbar wird oder wieder hergestellt ist (nicht erst beim nächsten Takt)
        IsVisibleChanged += (_, _) => { if (IsVisible) RefreshLiveSoon(); };
        StateChanged += (_, _) => { if (WindowState != WindowState.Minimized) RefreshLiveSoon(); };
        OnReady(() => { UpdateLiveNav(); RefreshLiveSoon(); });
    }

    /// <summary>Live-Daten jetzt holen, wenn die letzten älter als 3 s sind (Startseite oder Matches-Seite).</summary>
    private void RefreshLiveSoon()
    {
        if (DateTime.UtcNow - _liveAt > TimeSpan.FromSeconds(3)) _ = RefreshLiveAsync(true);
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
        if (b == null || _liveLoading || WindowState == WindowState.Minimized || !IsVisible || (_gameRunning && !IsActive && !force)) return;
        bool onLive = LivePage.Visibility == Visibility.Visible, onPlay = PlayPage.Visibility == Visibility.Visible;
        if (!onLive && !onPlay) return;
        var every = onLive ? TimeSpan.FromSeconds(5) : _openRegions.Count > 0 ? TimeSpan.FromSeconds(10) : TimeSpan.FromSeconds(30);
        if (!force && DateTime.UtcNow - _liveAt < every - TimeSpan.FromMilliseconds(500)) return;
        _liveLoading = true;
        try
        {
            _liveAt = DateTime.UtcNow;
            var state = await LeaderboardService.MatchesAsync(b);
            if (LeaderboardService.Base(SelectedServer?.Address) != b) { _liveAt = DateTime.MinValue; return; }   // inzwischen anderer Server
            _liveAvailable = state != null;
            UpdateLiveNav();
            if (state == null)
            {
                LiveLink.Visibility = Visibility.Collapsed;
                LiveBody.Visibility = Visibility.Collapsed;
                LiveEmpty.Text = Loc.T("live_none"); LiveEmpty.Visibility = Visibility.Visible;
                return;
            }
            LiveLinkText.Text = Loc.T("live_link", state.MatchCount, state.Searching);
            LiveLink.Visibility = Visibility.Visible;
            LiveIntro.Text = Loc.T("live_intro", state.PlayersOnline);
            LiveUpdated.Text = state.Updated is { } u ? Loc.T("live_updated", u.ToLocalTime().ToString("T")) : "";
            _liveState = state;
            RenderLive();
            RefreshRegionRows();
            RenderHours();
        }
        finally { _liveLoading = false; }
    }

    /// <summary>Region und Kategorie als Knöpfe (mit Zahlen), darunter nur der Inhalt der gewählten Kategorie.</summary>
    private void RenderLive()
    {
        var state = _liveState;
        if (state == null) return;
        bool show = state.Running && state.Regions.Count > 0;
        LiveBody.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        LiveEmpty.Text = state.Running ? Loc.T("live_empty") : Loc.T("live_stopped");
        LiveEmpty.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        if (!show) return;

        if (state.Regions.All(r => r.Name != _liveRegion))
            _liveRegion = (state.Regions.FirstOrDefault(r => r.Online > 0) ?? state.Regions[0]).Name;
        var region = state.Regions.First(r => r.Name == _liveRegion);

        FillChips(LiveRegionChips, "liveRegion", state.Regions.Select(r => (r.Name, "\uf0ac", $"{r.Name}  {r.Online}")), _liveRegion,
            v => { _liveRegion = v; Dispatcher.BeginInvoke(RenderLive); });
        FillChips(LiveCategoryChips, "liveCat", new[]
        {
            ("matches", "\uf05b", $"{Loc.T("live_cat_running")}  {region.Matches.Count}"),
            ("rooms", "\uf0c0", $"{Loc.T("live_cat_filling")}  {region.Rooms.Count}"),
            ("customs", "\uf013", $"{Loc.T("live_cat_customs")}  {region.Customs.Count}"),
            ("queues", "\uf002", $"{Loc.T("live_cat_searching")}  {region.Searching}")
        }, _liveCategory, v => { _liveCategory = v; Dispatcher.BeginInvoke(RenderLive); });

        LiveStatOnline.Text = region.Up ? region.Online.ToString("N0") : "–";
        LiveStatSearching.Text = region.Up ? region.Searching.ToString("N0") : "–";
        LiveStatMatches.Text = region.Up ? region.Matches.Count.ToString("N0") : "–";

        LiveMatchList.ItemsSource = _liveCategory == "matches" ? region.Matches : null;
        LiveRoomList.ItemsSource = _liveCategory == "rooms" ? region.Rooms : _liveCategory == "customs" ? region.Customs : null;
        LiveQueueList.ItemsSource = _liveCategory == "queues" ? region.Queues : null;
        int count = _liveCategory switch { "matches" => region.Matches.Count, "rooms" => region.Rooms.Count, "customs" => region.Customs.Count, _ => region.Queues.Count };
        LiveNone.Text = !region.Up ? Loc.T("live_region_down") : Loc.T("live_none_" + _liveCategory);
        LiveNone.Visibility = count == 0 || !region.Up ? Visibility.Visible : Visibility.Collapsed;
    }
}
