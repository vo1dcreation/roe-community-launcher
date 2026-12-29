using System.Windows.Media.Imaging;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using ROECommunityLauncher.Games;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Lounge: Solitär für die Wartezeit. Tages-Challenge (für alle dieselbe, geprüft lösbare Mischung) oder freies Spiel.
/// Die Zeit läuft nur, solange die Seite offen ist und RoE nicht läuft. Statistik und angefangene Spiele bleiben lokal
/// in solitaire.json; es wird nichts gesendet.
/// </summary>
public partial class MainWindow
{
    private SolitaireData? _lg;
    private SolitaireBoard? _board;
    private readonly DispatcherTimer _lgTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Stopwatch _lgClock = new();
    private bool _lgPreparing;
    private int _lgDeal;             // jede neue Mischung macht ältere, noch laufende ungültig
    private string _lgGameDay = "";  // Tag (yyyyMMdd) der Tages-Challenge auf dem Spielfeld
    private long _lgDelta;           // gemessene Zeit seit dem letzten Takt in ms

    private void LoungeNav_Click(object sender, RoutedEventArgs e) => ShowPage("lounge");

    private string _lgView = "home";

    private void OnLoungeShown(bool shown)
    {
        if (!shown)
        {
            _lgTimer.Stop();   // Takt nur, solange die Lounge offen ist
            SaveLounge(); SaveMines(); if (_solPresenceOn) _ = SendSolPresenceAsync(false); return;
        }
        // Erst beim ersten Öffnen laden: Spielstände, Kachelbilder (die Spielfelder entstehen erst beim Öffnen eines Spiels)
        _lg ??= SolitaireStore.Load();
        LgSolTileImg.Source ??= new BitmapImage(new Uri("pack://application:,,,/Assets/lounge/solitaire.jpg"));
        LgMsTileImg.Source ??= new BitmapImage(new Uri("pack://application:,,,/Assets/lounge/minesweeper.jpg"));
        if (!_lgTimerHooked) { _lgTimer.Tick += (_, _) => { TickLounge(); TickMines(); }; _lgTimerHooked = true; }
        _lgTimer.Start();
        _lgClock.Restart();
        ShowLoungeView(_lgView);
    }
    private bool _lgTimerHooked;

    /// <summary>Lounge-Ansicht: Übersicht (Spielkacheln), Solitär oder Minesweeper.</summary>
    private void ShowLoungeView(string view)
    {
        _lgView = view;
        LgHome.Visibility = view == "home" ? Visibility.Visible : Visibility.Collapsed;
        LgSolView.Visibility = view == "solitaire" ? Visibility.Visible : Visibility.Collapsed;
        LgMsView.Visibility = view == "mines" ? Visibility.Visible : Visibility.Collapsed;
        LoungePage.ScrollToTop();
        if (view != "solitaire" && _solPresenceOn) _ = SendSolPresenceAsync(false);
        if (view == "solitaire") OpenSolitaireView();
        else if (view == "mines") OpenMinesView();
        else UpdateLoungeHome();
    }

    private void UpdateLoungeHome()
    {
        if (_lg == null) return;
        LgSolStat.Text = _lg.DailyDate == SolitaireStore.Today && _lg.DailyBestMs > 0 ? Loc.T("lg_home_sol_done", Clock(_lg.DailyBestMs)) : Loc.T("trf_sol_daily");
        LgMsStat.Text = _lg.MsBest.TryGetValue("easy", out var b) && b > 0 ? Loc.T("ms_home_best", Clock(b)) : "";
    }

    private void LgOpenSol_Click(object sender, RoutedEventArgs e) => ShowLoungeView("solitaire");
    private void LgOpenMs_Click(object sender, RoutedEventArgs e) => ShowLoungeView("mines");
    private void LgBack_Click(object sender, RoutedEventArgs e) { SaveLounge(); SaveMines(); ShowLoungeView("home"); }

    private void OpenSolitaireView()
    {
        if (_lg == null) return;
        if (_board == null)
        {
            _board = new SolitaireBoard { SuitNames = new[] { Loc.T("lg_spades"), Loc.T("lg_hearts"), Loc.T("lg_diamonds"), Loc.T("lg_clubs") } };
            _board.Moved += OnBoardMoved;
            LgBoardHost.Children.Add(_board);
        }
        _ = RefreshSolBoardAsync();
        if (_lg.Pending != "") _ = SubmitPendingAsync(false);
        RenderLoungeModes();
        // Tages-Challenge von gestern neu öffnen; ein angefangenes, noch offenes Spiel bleibt aber stehen
        if (_board.Game == null || (_lg.Mode == "daily" && _lgGameDay != SolitaireStore.Today && _board.Game is not { Started: true, Won: false }))
            _ = OpenModeAsync(_lg.Mode, false);
        UpdateLounge();
    }

    private void RenderLoungeModes() =>
        FillChips(LgModeChips, "lgMode", new[] { ("daily", "", Loc.T("lg_daily")), ("free", "", Loc.T("lg_free")) }, _lg?.Mode ?? "daily",
            id => Dispatcher.BeginInvoke(async () => await OpenModeAsync(id, false)));

    /// <summary>Modus öffnen: angefangenes Spiel fortsetzen, sonst neu mischen (nur lösbare Mischungen).</summary>
    private async Task OpenModeAsync(string mode, bool fresh)
    {
        if (_lg == null || _board == null || _lgPreparing) return;
        SaveLounge();
        _lg.Mode = mode;
        var today = SolitaireStore.Today;
        Klondike? g = null;
        if (!fresh)
            g = mode == "daily"
                ? (_lg.SavedDailyDate == today ? Klondike.Decode(_lg.SavedDaily) : null)
                : Klondike.Decode(_lg.SavedFree);
        if (g == null || (g.Won && mode == "free"))
        {
            var deal = ++_lgDeal;
            _lgPreparing = true;
            LgPreparing.Visibility = Visibility.Visible;
            _board.Visibility = Visibility.Hidden;
            try
            {
                int seed;
                if (mode == "daily" && _lg.DailyDate == today && _lg.DailySeed != 0) seed = _lg.DailySeed;
                else if (mode == "daily" && SolOnline && await SolitaireService.DayAsync(_cfg.SupportUrl!, today) is int serverSeed)
                {
                    seed = serverSeed;
                    if (deal == _lgDeal) { _lg.DailyDate = today; _lg.DailySeed = seed; _lg.DailyBestMs = 0; }
                }
                else
                {
                    var start = mode == "daily" ? int.Parse(today) % 1_000_000 * 100 : Random.Shared.Next(1, int.MaxValue / 2);
                    seed = await RunSolver(start);
                    if (mode == "daily" && deal == _lgDeal) { _lg.DailyDate = today; _lg.DailySeed = seed; _lg.DailyBestMs = 0; }
                }
                g = Klondike.Deal(seed);
            }
            finally
            {
                if (deal == _lgDeal)
                {
                    _lgPreparing = false;
                    LgPreparing.Visibility = Visibility.Collapsed;
                    _board.Visibility = Visibility.Visible;
                }
            }
            if (deal != _lgDeal) return;   // inzwischen wurde anders gemischt (z. B. Herausforderung)
        }
        if (mode == "daily" || fresh) { if (mode == "daily" || _lg.ChallengeSeed != g.Seed) { _lg.ChallengeWith = ""; _lg.ChallengeSeed = 0; } }
        _board.SetGame(g);
        if (mode == "daily") _lgGameDay = today;
        _lgCountedGame = g.Moves > 0 ? g : null;
        RenderLoungeModes();
        SaveLounge();
        UpdateLounge();
    }

    /// <summary>Löser auf eigenem Thread mit großem Stack (tiefe Suche), damit die Oberfläche nicht hängt.</summary>
    private static Task<int> RunSolver(int start)
    {
        var tcs = new TaskCompletionSource<int>();
        var t = new Thread(() =>
        {
            try { tcs.SetResult(KlondikeSolver.FirstSolvableSeed(start)); }
            catch (Exception ex) { Log.Write("solitaire solver: " + ex.Message); tcs.SetResult(start); }
        }, 64 * 1024 * 1024) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
        t.Start();
        return tcs.Task;
    }

    /// <summary>Das Spiel, das schon als „gespielt“ gezählt wurde (Undo setzt Moves zurück, darf nicht erneut zählen).</summary>
    private Klondike? _lgCountedGame;

    /// <summary>Kartenfarben-Namen (Barrierefreiheit) nach Sprachwechsel aktualisieren.</summary>
    private void RefreshSuitNames()
    {
        if (_board == null) return;
        _board.SuitNames = new[] { Loc.T("lg_spades"), Loc.T("lg_hearts"), Loc.T("lg_diamonds"), Loc.T("lg_clubs") };
        _board.Render();
    }

    private void OnBoardMoved()
    {
        var g = _board?.Game; if (g == null || _lg == null) return;
        if (g.Moves == 1 && !ReferenceEquals(_lgCountedGame, g)) { _lg.Played++; _lgCountedGame = g; }
        if (g.Won) OnLoungeWon(g);
        SaveLounge();
        UpdateLounge();
    }

    private void OnLoungeWon(Klondike g)
    {
        if (_lg == null) return;
        _lg.Won++;
        if (_lg.BestMs == 0 || g.ElapsedMs < _lg.BestMs) _lg.BestMs = g.ElapsedMs;
        if (_lg.Mode == "daily")
        {
            var day = _lgGameDay;   // Tag des Spiels, auch wenn inzwischen Mitternacht war
            if (_lg.DailyDate == day && (_lg.DailyBestMs == 0 || g.ElapsedMs < _lg.DailyBestMs)) _lg.DailyBestMs = g.ElapsedMs;
            if (_lg.LastDailyWin != day)
            {
                var before = DateTime.ParseExact(day, "yyyyMMdd", CultureInfo.InvariantCulture).AddDays(-1).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                _lg.Streak = _lg.LastDailyWin == before ? _lg.Streak + 1 : 1;
                _lg.LastDailyWin = day;
            }
        }
        LgWinText.Text = Loc.T(_lg.Mode == "daily" ? "lg_win_daily" : "lg_win_text");
        LgWinRank.Visibility = Visibility.Collapsed;
        var challenge = _lg.Mode == "free" && _lg.ChallengeWith != "" && _lg.ChallengeSeed == g.Seed;
        LgWinSend.Content = challenge ? string.Format(Loc.T("lg_ch_send").ToUpper(UiCulture), _lg.ChallengeWith) : "";
        LgWinSend.Visibility = challenge ? Visibility.Visible : Visibility.Collapsed;
        if (_lg.Mode == "daily")
        {
            var who = SolWho;   // Konto und Server merken, damit nur dieses Konto die Zeit einreicht
            _lg.PendingName = who?.Name ?? ""; _lg.PendingServer = who?.Server ?? "";
            _lg.Pending = string.Join("|", _lg.DailyDate, g.Seed, g.ElapsedMs, g.Score, g.MovesText); _ = SubmitPendingAsync(true);
        }
        _ = SendSolPresenceAsync(false);
        LgWinTime.Text = Clock(g.ElapsedMs);
        LgWinMoves.Text = g.Moves.ToString();
        LgWinScore.Text = g.Score.ToString();
        LgWin.Visibility = Visibility.Visible;
    }

    /// <summary>Zeit läuft nur auf der offenen Seite, nicht minimiert und nicht, solange RoE läuft.</summary>
    private void TickLounge()
    {
        var dt = _lgClock.ElapsedMilliseconds; _lgClock.Restart();
        _lgDelta = dt;
        var g = _board?.Game;
        var paused = _gameRunning;
        LgPaused.Visibility = paused && g is { Started: true, Won: false } ? Visibility.Visible : Visibility.Collapsed;
        if (g == null || !g.Started || g.Won || paused || LoungePage.Visibility != Visibility.Visible || LgSolView.Visibility != Visibility.Visible || WindowState == WindowState.Minimized || !IsVisible) return;
        g.ElapsedMs += dt;
        LgTime.Text = Clock(g.ElapsedMs);
        // „spielt gerade Solitär“ alle 60 s auffrischen (nur wenn erlaubt)
        if (_u.SolitaireStatus && DateTime.UtcNow - _solPresenceAt > TimeSpan.FromSeconds(60)) _ = SendSolPresenceAsync(true);
        if (DateTime.UtcNow - _solBoardAt > TimeSpan.FromSeconds(60)) _ = RefreshSolBoardAsync(timer: true);
    }

    private void UpdateLounge()
    {
        var g = _board?.Game; if (_lg == null) return;
        LgTime.Text = Clock(g?.ElapsedMs ?? 0);
        LgMoves.Text = Loc.T("lg_moves", g?.Moves ?? 0);
        LgScore.Text = Loc.T("lg_points", g?.Score ?? 0);
        LgUndoButton.IsEnabled = g?.CanUndo == true && !g.Won;
        LgAutoButton.Visibility = g?.CanAutoFinish == true ? Visibility.Visible : Visibility.Collapsed;
        if (g is not { Won: true }) LgWin.Visibility = Visibility.Collapsed;
        var ch = _lg.Mode == "free" && _lg.ChallengeWith != "" && g != null && _lg.ChallengeSeed == g.Seed;
        LgChallengeBar.Visibility = ch ? Visibility.Visible : Visibility.Collapsed;
        if (ch) LgChallengeText.Text = Loc.T("lg_ch_bar", _lg.ChallengeWith);
        LgToday.Text = Dates.Day(DateTime.Now);
        LgTodayBest.Text = _lg.DailyDate == SolitaireStore.Today && _lg.DailyBestMs > 0 ? Clock(_lg.DailyBestMs) : Loc.T("lg_today_open");
        LgPlayed.Text = _lg.Played.ToString();
        LgWonPct.Text = _lg.Played > 0 ? $"{Math.Round(100.0 * _lg.Won / _lg.Played)} %" : "–";
        LgBest.Text = _lg.BestMs > 0 ? Clock(_lg.BestMs) : "–";
        LgStreak.Text = _lg.Streak.ToString();
    }

    private static string Clock(long ms) { var s = ms / 1000; return $"{s / 60}:{s % 60:00}"; }

    private void SaveLounge()
    {
        if (_lg == null) return;
        var g = _board?.Game;
        if (g != null && !_lgPreparing)   // während des Mischens gehört das Spiel noch zum vorigen Modus (schon gespeichert)
        {
            if (_lg.Mode == "daily") { _lg.SavedDaily = g.Encode(); _lg.SavedDailyDate = _lgGameDay; }
            else _lg.SavedFree = g.Encode();
        }
        SolitaireStore.Save(_lg);
    }

    private void LgUndo_Click(object sender, RoutedEventArgs e) { if (_lgPreparing) return; _board?.Game?.Undo(); _board?.Render(); SaveLounge(); UpdateLounge(); }
    private void LgHint_Click(object sender, RoutedEventArgs e) => _board?.ShowHint();
    private void LgAuto_Click(object sender, RoutedEventArgs e) { if (!_lgPreparing && _board?.Game is { } g) { g.AutoFinish(); _board.Render(); OnBoardMoved(); } }
    private async void LgNew_Click(object sender, RoutedEventArgs e)
    {
        // Tages-Challenge: „Neu“ beginnt dieselben Karten von vorn; freies Spiel: neue Mischung
        if (_lg?.Mode == "daily" && _lg.DailySeed != 0 && _board != null && !_lgPreparing && _lgGameDay == SolitaireStore.Today && _lg.DailyDate == _lgGameDay) { _board.SetGame(Klondike.Deal(_lg.DailySeed)); SaveLounge(); UpdateLounge(); return; }
        await OpenModeAsync(_lg?.Mode ?? "free", true);
    }
    private void LgAgain_Click(object sender, RoutedEventArgs e) => LgNew_Click(sender, e);
    private async void LgFree_Click(object sender, RoutedEventArgs e) => await OpenModeAsync("free", true);
}
