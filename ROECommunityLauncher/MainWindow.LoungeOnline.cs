using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ROECommunityLauncher.Games;
using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Solitär mit anderen: Tages-Bestenliste (Support-Seite spielt die Züge nach), „spielt gerade Solitär“ in der
/// Freundesliste (nur wenn in den Einstellungen erlaubt) und Herausforderungen per Flüstern mit denselben Karten.
/// </summary>
public partial class MainWindow
{
    private Dictionary<string, DateTimeOffset> _solPlaying = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _solPresenceAt = DateTime.MinValue, _solBoardAt = DateTime.MinValue;
    private bool _solPresenceOn;
    private readonly DispatcherTimer _solWhoTimer = new() { Interval = TimeSpan.FromSeconds(60) };
    private static readonly Regex ChallengeRx = new(@"Solitaire challenge #(\d{4,10})(?!\S* solved)", RegexOptions.CultureInvariant);

    private bool SolOnline => RoadmapService.Enabled(_cfg.SupportUrl);
    private RmIdentity? SolWho => RoadmapService.Identity(SelectedServer?.Address, (AccountBox.SelectedItem as AccountItem)?.Account);

    private void InitSolitaireOnline()
    {
        _solWhoTimer.Tick += async (_, _) => await RefreshSolPlayingAsync();
        _solWhoTimer.Start();
        OnReady(async () => { await Task.Delay(TimeSpan.FromSeconds(8)); await RefreshSolPlayingAsync(); });
        Closed += (_, _) => { if (_solPresenceOn && SolWho is { } w && SolOnline) _ = SolitaireService.PresenceAsync(_cfg.SupportUrl!, w, false); };
    }

    /// <summary>Für das Menü im Infobereich: heutige Tages-Challenge schon gelöst?</summary>
    private bool DailySolvedToday() { var d = _lg ?? SolitaireStore.Load(); return d.DailyDate == SolitaireStore.Today && d.DailyBestMs > 0; }

    // ---------- Bestenliste ----------
    private async Task RefreshSolBoardAsync(bool timer = false)
    {
        _solBoardAt = DateTime.UtcNow;
        if (_lg == null || !SolOnline || SelectedServer?.Address is not { Length: > 0 } addr) { LgBoardList.Children.Clear(); LgBoardInfo.Text = Loc.T("lg_board_off"); return; }
        var me = SolWho?.Name;
        var b = await SolitaireService.BoardAsync(_cfg.SupportUrl!, AvatarService.ServerKey(addr), SolitaireStore.Today, me, timer);
        LgBoardList.Children.Clear();
        if (b == null) { LgBoardInfo.Text = Loc.T("lg_board_off"); return; }
        var rows = b.Rows.Take(10).ToList();
        foreach (var r in rows) LgBoardList.Children.Add(SolRowEl(r));
        if (b.Me is { } m && rows.All(r => !r.Me)) { LgBoardList.Children.Add(new TextBlock { Text = "…", Foreground = Brushes.Gray, Margin = new Thickness(0, 2, 0, 2) }); LgBoardList.Children.Add(SolRowEl(m)); }
        LgBoardInfo.Text = b.Total == 0 ? Loc.T("lg_board_empty") : Loc.T("lg_board_total", b.Total);
    }

    private FrameworkElement SolRowEl(SolRow r)
    {
        var medal = r.Rank switch { 1 => Color.FromRgb(0xFF, 0xC9, 0x4D), 2 => Color.FromRgb(0xC9, 0xD3, 0xDD), 3 => Color.FromRgb(0xD9, 0x8A, 0x4E), _ => Color.FromRgb(0x71, 0x83, 0x96) };
        var g = new Grid { Margin = new Thickness(0, 0, 0, 0) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var rank = new TextBlock { Text = r.Rank.ToString(), FontWeight = FontWeights.Black, Foreground = new SolidColorBrush(medal), FontSize = 13 };
        var name = new TextBlock { Text = r.Me ? r.Name + "  " + Loc.T("lg_board_you") : r.Name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
        var time = new TextBlock { Text = Clock(r.Ms), FontSize = 13, FontWeight = FontWeights.Bold, Foreground = r.Me ? (Brush)FindResource("OrangeBrush") : Brushes.White };
        Grid.SetColumn(name, 1); Grid.SetColumn(time, 2);
        g.Children.Add(rank); g.Children.Add(name); g.Children.Add(time);
        return new Border { BorderBrush = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 7, 0, 7), Child = g };
    }

    /// <summary>Gelöste Tages-Challenge einreichen; klappt es nicht (offline, Tag noch ohne Mischung), später erneut.</summary>
    private async Task SubmitPendingAsync(bool showInOverlay)
    {
        if (_lg == null || _lg.Pending == "" || !SolOnline || SolWho is not { } who) return;
        // Nur mit dem Konto einreichen, das gelöst hat (ältere Einträge ohne Angabe wie bisher)
        if (_lg.PendingName != "" && (!_lg.PendingName.Equals(who.Name, StringComparison.OrdinalIgnoreCase) || _lg.PendingServer != who.Server)) return;
        var p = _lg.Pending.Split('|');
        if (p.Length < 5 || !int.TryParse(p[1], out var seed) || !long.TryParse(p[2], out var ms) || !int.TryParse(p[3], out var score)) { _lg.Pending = ""; return; }
        var res = await SolitaireService.SubmitAsync(_cfg.SupportUrl!, who, p[0], seed, ms, score, p[4]);
        if (res.Ok || res.Error is not ("offline" or "noseed" or "limit" or "identity"))
        {
            _lg.Pending = "";
            SolitaireStore.Save(_lg);
            if (!res.Ok) Log.Write("solitaire submit: " + res.Error);
        }
        if (showInOverlay && LgWin.Visibility == Visibility.Visible)
        {
            LgWinRank.Text = res.Ok ? Loc.T("lg_win_rank", res.Rank, res.Total) : Loc.T("lg_win_offline");
            LgWinRank.Visibility = Visibility.Visible;
        }
        await RefreshSolBoardAsync();
    }

    // ---------- „spielt gerade Solitär“ ----------
    private async Task SendSolPresenceAsync(bool playing)
    {
        _solPresenceAt = DateTime.UtcNow;
        if (playing && !_u.SolitaireStatus) return;
        if (!playing && !_solPresenceOn) return;
        if (!SolOnline || SolWho is not { } who) return;
        _solPresenceOn = playing;
        await SolitaireService.PresenceAsync(_cfg.SupportUrl!, who, playing);
    }

    private async Task RefreshSolPlayingAsync()
    {
        if (!SolOnline || _friends == null || SelectedServer?.Address is not { Length: > 0 } addr || WindowState == WindowState.Minimized || !IsVisible || _gameRunning) return;
        var names = _friends.Friends.Where(f => f.State != "offline" || f.Launcher).Select(f => f.Name).ToList();
        if (names.Count == 0) { if (_solPlaying.Count > 0 || _friendAway.Count > 0) { _solPlaying.Clear(); _friendAway.Clear(); RenderFriends(); } return; }
        var who = await SolitaireService.WhoAsync(_cfg.SupportUrl!, AvatarService.ServerKey(addr), names);
        if (who == null) return;
        var changed = who.Playing.Count != _solPlaying.Count || who.Playing.Keys.Any(k => !_solPlaying.ContainsKey(k)) || !who.Away.SetEquals(_friendAway);
        _solPlaying = who.Playing;
        _friendAway = who.Away;
        if (changed) RenderFriends();
    }

    // ---------- Herausforderungen ----------
    private static int? ChallengeSeed(string text)
    {
        var m = ChallengeRx.Match(text ?? "");
        return m.Success && int.TryParse(m.Groups[1].Value, out var s) && s > 0 ? s : null;
    }

    /// <summary>Freund herausfordern: lösbare Mischung suchen, per Flüstern schicken und selbst dieselben Karten öffnen.</summary>
    private async Task ChallengeAsync(string name)
    {
        var ctx = _social;
        if (ctx == null || ctx.Token == "" || !_feat.Chat) return;
        var seed = await RunSolver(Random.Shared.Next(10_000, int.MaxValue / 2));
        SocialClient.Result r;
        try { r = await SocialClient.SayAsync(ctx.Ip, ctx.Folder, ctx.Token, name, $"♠ Solitaire challenge #{seed}: open the Lounge in the RoE Community Launcher and play the same cards!"); }
        catch (Exception ex) { FriendsStatus.Text = SpAddStatus.Text = ex.Message; return; }
        if (!r.Ok) { FriendsStatus.Text = SpAddStatus.Text = r.Message; return; }
        await StartChallengeAsync(name, seed);
    }

    private async Task AcceptChallengeAsync(string from, int seed) => await StartChallengeAsync(from, seed);

    private Task StartChallengeAsync(string with, int seed)
    {
        _lgView = "solitaire";
        ShowPage("lounge");
        if (_lg == null || _board == null) return Task.CompletedTask;
        SaveLounge();
        // Noch laufende Mischung (z. B. Tages-Challenge beim ersten Öffnen) verwerfen, sie darf diese nicht überschreiben
        _lgDeal++;
        _lgPreparing = false;
        LgPreparing.Visibility = Visibility.Collapsed;
        _board.Visibility = Visibility.Visible;
        _lg.Mode = "free";
        _lg.ChallengeWith = with;
        _lg.ChallengeSeed = seed;
        _board.SetGame(Klondike.Deal(seed));
        RenderLoungeModes();
        SaveLounge();
        UpdateLounge();
        return Task.CompletedTask;
    }

    private async void LgWinSend_Click(object sender, RoutedEventArgs e)
    {
        var g = _board?.Game; var ctx = _social;
        if (g == null || _lg == null || ctx == null || _lg.ChallengeWith == "") return;
        SocialClient.Result r;
        try
        {
            r = await SocialClient.SayAsync(ctx.Ip, ctx.Folder, ctx.Token, _lg.ChallengeWith,
                $"♠ Solitaire challenge #{g.Seed} solved in {Clock(g.ElapsedMs)} ({g.Moves} moves)");
        }
        catch (Exception ex) { FriendsStatus.Text = SpAddStatus.Text = ex.Message; return; }
        if (r.Ok) { LgWinSend.Visibility = Visibility.Collapsed; OpenChannel(_lg.ChallengeWith); _lg.ChallengeWith = ""; SaveLounge(); }
    }
}
