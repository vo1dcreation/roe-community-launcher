using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ROECommunityLauncher.Games;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Lounge: Minesweeper im RoE-Stil (Leicht 9×9/10, Mittel 16×16/40, Schwer 30×16/99). Erstes Feld ist immer sicher.
/// Zeit läuft nur bei offener Ansicht und nicht, solange RoE läuft. Statistik und Bestzeiten bleiben lokal.
/// </summary>
public partial class MainWindow
{
    private MinesBoard? _mines;

    private void OpenMinesView()
    {
        if (_lg == null) return;
        if (_mines == null)
        {
            _mines = new MinesBoard();
            _mines.Changed += OnMinesChanged;
            MsBoardHost.Children.Add(_mines);
            _mines.SetGame(new Minesweeper(_lg.MsLevel));
        }
        RenderMinesLevels();
        UpdateMines();
    }

    private void RenderMinesLevels() =>
        FillChips(MsLevelChips, "msLevel", new[] { ("easy", "", Loc.T("ms_easy")), ("medium", "", Loc.T("ms_medium")), ("hard", "", Loc.T("ms_hard")) },
            _lg?.MsLevel ?? "easy", id => Dispatcher.BeginInvoke(() => { if (_lg == null) return; _lg.MsLevel = id; NewMines(); }));

    private void NewMines()
    {
        if (_lg == null || _mines == null) return;
        _mines.SetGame(new Minesweeper(_lg.MsLevel));
        MsEnd.Visibility = Visibility.Collapsed;
        RenderMinesLevels();
        UpdateMines();
        SaveMines();
    }

    private bool _msEndRecord;

    /// <summary>Offene Ergebnis-Einblendung nach Sprachwechsel neu beschriften.</summary>
    private void RefreshMinesEndText()
    {
        var g = _mines?.Game;
        if (g == null || !g.Over || MsEnd.Visibility != Visibility.Visible) return;
        if (g.Won)
        {
            MsEndTitle.Text = Loc.T("ms_win_title");
            MsEndText.Text = Loc.T(_msEndRecord ? "ms_win_record" : "ms_win_text", Clock(g.ElapsedMs));
        }
        else
        {
            MsEndTitle.Text = Loc.T("ms_lose_title");
            MsEndText.Text = Loc.T("ms_lose_text");
        }
    }

    private void OnMinesChanged()
    {
        var g = _mines?.Game; if (g == null || _lg == null) return;
        if (g.Over && MsEnd.Visibility != Visibility.Visible)
        {
            _lg.MsPlayed++;
            if (g.Won)
            {
                _lg.MsWon++;
                var best = _lg.MsBest.TryGetValue(g.Level, out var b) ? b : 0;
                var record = best == 0 || g.ElapsedMs < best;
                if (record) _lg.MsBest[g.Level] = g.ElapsedMs;
                _msEndRecord = record;
                MsEndIcon.Text = ""; MsEndIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x7F, 0xD6, 0xA0));
                MsEndTitle.Text = Loc.T("ms_win_title");
                MsEndText.Text = Loc.T(record ? "ms_win_record" : "ms_win_text", Clock(g.ElapsedMs));
            }
            else
            {
                MsEndIcon.Text = ""; MsEndIcon.Foreground = (Brush)FindResource("OrangeBrush");
                MsEndTitle.Text = Loc.T("ms_lose_title");
                MsEndText.Text = Loc.T("ms_lose_text");
            }
            MsEnd.Visibility = Visibility.Visible;
            SaveMines();
        }
        UpdateMines();
    }

    private void TickMines()
    {
        var g = _mines?.Game;
        MsPaused.Visibility = _gameRunning && g is { Started: true, Over: false } ? Visibility.Visible : Visibility.Collapsed;
        if (g == null || !g.Started || g.Over || _gameRunning || LoungePage.Visibility != Visibility.Visible || LgMsView.Visibility != Visibility.Visible
            || WindowState == WindowState.Minimized || !IsVisible) return;
        g.ElapsedMs += Math.Min(_lgDelta, 2000);   // gemessene Zeit; nach Standby gedeckelt
        MsTime.Text = Clock(g.ElapsedMs);
    }

    private void UpdateMines()
    {
        var g = _mines?.Game; if (g == null || _lg == null) return;
        MsMinesLeft.Text = g.FlagsLeft.ToString();
        MsTime.Text = Clock(g.ElapsedMs);
        MsPlayed.Text = _lg.MsPlayed.ToString();
        MsWonPct.Text = _lg.MsPlayed > 0 ? $"{Math.Round(100.0 * _lg.MsWon / _lg.MsPlayed)} %" : "–";
        MsBestList.Children.Clear();
        foreach (var (id, key) in new[] { ("easy", "ms_easy"), ("medium", "ms_medium"), ("hard", "ms_hard") })
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 0) };
            var t = new TextBlock { Text = _lg.MsBest.TryGetValue(id, out var b) && b > 0 ? Clock(b) : "–", FontWeight = FontWeights.Bold, FontSize = 13 };
            DockPanel.SetDock(t, Dock.Right);
            row.Children.Add(t);
            row.Children.Add(new TextBlock { Text = Loc.T(key), FontSize = 13 });
            MsBestList.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 7, 0, 7), Child = row });
        }
    }

    private void SaveMines() { if (_lg != null) SolitaireStore.Save(_lg); }

    private void MsNew_Click(object sender, RoutedEventArgs e) => NewMines();
    private void MsShowBoard_Click(object sender, RoutedEventArgs e) => MsEnd.Visibility = Visibility.Collapsed;
}
