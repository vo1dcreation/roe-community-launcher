using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Rangliste des ausgewählten Servers über seine öffentliche Schnittstelle (nur lesen, ohne Anmeldung).
/// Abgefragt wird nur, während die Seite offen ist; der Server liefert höchstens jede Minute neue Zahlen.
/// </summary>
public partial class MainWindow
{
    private string? _lbBase;
    private LbInfo? _lbInfo;
    private string _lbRegion = "", _lbTeam = "solo", _lbView = "tpp", _lbSort = "rating", _lbSeason = "current";
    private readonly List<LbRow> _lbRows = new();
    private int _lbTotal;
    private bool _lbLoading, _lbRerun;
    private int _lbGen;        // neue Auswahl oder Server: Ergebnisse laufender Abrufe verwerfen
    private DateTime _lbAt = DateTime.MinValue;   // Stand der ersten Seite
    private LbRow? _lbFound;   // Treffer der Suche außerhalb der geladenen Zeilen

    private void InitLeaderboard()
    {
        ServerBox.SelectionChanged += (_, _) => UpdateLeaderboardNav();
        OnReady(UpdateLeaderboardNav);
        Loc.Changed += OnLbLanguageChanged;
        Closed += (_, _) => Loc.Changed -= OnLbLanguageChanged;
    }

    /// <summary>Filter-Knöpfe in der neuen Sprache; die Zeilen (mit ihren Texten) beim nächsten Anzeigen neu laden.</summary>
    private void OnLbLanguageChanged()
    {
        if (_lbInfo is not { Regions.Count: > 0 }) return;
        BuildLbFilters();
        _lbGen++; _lbRows.Clear(); _lbTotal = 0; _lbFound = null;
        if (LeaderboardPage.Visibility == Visibility.Visible) _ = LoadLeaderboardAsync(true);
    }

    private void UpdateLeaderboardNav()
    {
        var b = LeaderboardService.Base(SelectedServer?.Address);
        LeaderboardNav.Visibility = b != null ? Visibility.Visible : Visibility.Collapsed;
        if (b == _lbBase) return;
        _lbGen++; _lbBase = b; _lbInfo = null; _lbRows.Clear(); _lbTotal = 0; _lbFound = null;
        if (LeaderboardPage.Visibility == Visibility.Visible)
        {
            if (b == null) ShowPage("play");
            else _ = LoadLeaderboardAsync(true);
        }
    }

    private async void LeaderboardNav_Click(object sender, RoutedEventArgs e)
    {
        ShowPage("leaderboard");
        // Beim erneuten Anzeigen nichts anhängen (sonst kämen jedes Mal 100 Zeilen dazu): nach 5 Minuten neu laden, sonst nur
        // eigene Platzierung und Freunde auffrischen
        if (_lbRows.Count == 0 || DateTime.UtcNow - _lbAt > TimeSpan.FromMinutes(5)) { await LoadLeaderboardAsync(true, keep: true); return; }
        var gen = _lbGen;
        await UpdateMyPlacementAsync();
        if (gen == _lbGen) RenderLeaderboard();
    }

    private async void LbRefresh_Click(object sender, RoutedEventArgs e) => await LoadLeaderboardAsync(true);

    private string MyAccountName => (AccountBox.SelectedItem as AccountItem)?.Account?.Name ?? "";

    /// <summary>Lädt (falls nötig) die Auswahl des Servers und die erste Seite.</summary>
    private async Task LoadLeaderboardAsync(bool reset, bool keep = false)   // keep: alte Zeilen stehen lassen, bis neue da sind
    {
        if (reset) _lbGen++;
        if (_lbBase == null) return;
        if (_lbLoading) { _lbRerun |= reset; return; }   // läuft noch: neue Auswahl danach laden
        _lbLoading = true;
        var gen = _lbGen;
        LbRefreshButton.IsEnabled = false;
        try
        {
            if (_lbInfo == null || _lbInfo.Regions.Count == 0)
            {
                var info = await LeaderboardService.InfoAsync(_lbBase);
                if (gen != _lbGen) return;
                _lbInfo = info;
                if (_lbInfo == null) { ShowLbMessage(Loc.T("lb_offline")); return; }
                if (_lbInfo.Regions.Count == 0) { ShowLbMessage(Loc.T("lb_none")); return; }
                if (_lbInfo.Regions.All(r => r.Id != _lbRegion)) _lbRegion = _lbInfo.Regions[0].Id;
                Pick(ref _lbTeam, _lbInfo.Teams); Pick(ref _lbView, _lbInfo.Views); Pick(ref _lbSort, _lbInfo.Sorts); Pick(ref _lbSeason, _lbInfo.Seasons);
                BuildLbFilters();
            }
            if (reset && !keep) { _lbRows.Clear(); _lbTotal = 0; _lbFound = null; }
            var page = await LeaderboardService.PageAsync(_lbBase, _lbRegion, _lbTeam, _lbView, _lbSort, _lbSeason, reset ? 0 : _lbRows.Count);
            if (gen != _lbGen) return;
            if (page == null) { if (_lbRows.Count == 0) ShowLbMessage(Loc.T("lb_offline")); return; }
            if (reset) { _lbRows.Clear(); _lbFound = null; }
            foreach (var r in page.Rows) if (_lbRows.All(x => x.Rank != r.Rank || x.Name != r.Name)) _lbRows.Add(r);
            _lbTotal = page.Total;
            if (reset) _lbAt = DateTime.UtcNow;
            LbUpdated.Text = page.Updated is { } u ? Loc.T("lb_updated", Dates.Time(u.ToLocalTime())) : "";
            LbIntro.Text = SeasonText(page);
            await UpdateMyPlacementAsync();
            if (gen != _lbGen) return;
            RenderLeaderboard();
        }
        finally
        {
            _lbLoading = false; LbRefreshButton.IsEnabled = true;
            if (_lbRerun) { _lbRerun = false; _ = LoadLeaderboardAsync(true); }
        }

        static void Pick(ref string current, List<string> offered) { if (offered.Count > 0 && !offered.Contains(current)) current = offered[0]; }
    }

    private string SeasonText(LbPage p)
    {
        var region = _lbInfo?.Regions.FirstOrDefault(r => r.Id == _lbRegion).Name ?? "";
        if (p.SeasonStart is { } s)
            return p.SeasonEnd is { } e
                ? Loc.T("lb_intro_past", region, Dates.Day(s.ToLocalTime()), Dates.Day(e.ToLocalTime()))
                : Loc.T("lb_intro_season", region, Dates.Day(s.ToLocalTime()));
        return Loc.T("lb_intro", region);
    }

    private void ShowLbMessage(string text)
    {
        LbFilters.Visibility = _lbInfo?.Regions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        LbList.ItemsSource = null; LbHead.Visibility = Visibility.Collapsed; LbMoreButton.Visibility = Visibility.Collapsed; LbMeCard.Visibility = Visibility.Collapsed;
        LbEmpty.Text = text; LbEmpty.Visibility = Visibility.Visible;
    }

    private void BuildLbFilters()
    {
        if (_lbInfo == null) return;
        async void Reload() => await LoadLeaderboardAsync(true);
        FillChips(LbRegions, "lbRegion", _lbInfo.Regions.Select(r => (r.Id, "\uf0ac", r.Name)), _lbRegion, v => { _lbRegion = v; Reload(); });
        FillChips(LbTeams, "lbTeam", _lbInfo.Teams.Select(t => (t, t == "solo" ? "\uf007" : "\uf0c0", t.ToUpperInvariant())), _lbTeam, v => { _lbTeam = v; Reload(); });
        FillChips(LbViews, "lbView", _lbInfo.Views.Select(t => (t, t == "fpp" ? "\uf06e" : "\uf03d", t.ToUpperInvariant())), _lbView, v => { _lbView = v; Reload(); });
        FillChips(LbSorts, "lbSort", _lbInfo.Sorts.Select(t => (t, t switch { "kills" => "\uf05b", "survival" => "\uf5a2", _ => "\uf005" },
            Loc.T("lb_sort_" + t) is var l && l != "lb_sort_" + t ? l : t)), _lbSort, v => { _lbSort = v; Reload(); });
        FillChips(LbSeasons, "lbSeason", _lbInfo.Seasons.Select(t => (t, t == "previous" ? "\uf1da" : "\uf073",
            Loc.T("lb_season_" + t) is var l && l != "lb_season_" + t ? l : t)), _lbSeason, v => { _lbSeason = v; Reload(); });
        LbSeasons.Visibility = _lbInfo.Seasons.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        LbFilters.Visibility = Visibility.Visible;
    }

    /// <summary>Auswahl-Knöpfe mit Symbol (Rangliste, Matches). Der Handler hängt erst nach dem Setzen der Auswahl.</summary>
    private void FillChips(WrapPanel panel, string group, IEnumerable<(string Id, string Icon, string Label)> items, string current, Action<string> picked)
    {
        panel.Children.Clear();
        foreach (var (id, icon, label) in items)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock { Text = icon, Style = (Style)FindResource("Icon"), FontSize = 12, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(new TextBlock { Text = label.ToUpper(UiCulture), VerticalAlignment = VerticalAlignment.Center });
            var rb = new RadioButton { Content = content, GroupName = group, IsChecked = id == current, Style = (Style)FindResource("LangChip"), Margin = new Thickness(0, 0, 8, 8) };
            if (group == "lbTeam" && id == "squad") rb.ToolTip = Loc.T("lb_squad_tip");
            rb.Checked += (_, _) => picked(id);
            panel.Children.Add(rb);
        }
    }

    private async Task UpdateMyPlacementAsync()
    {
        var me = MyAccountName;
        LbMeCard.Visibility = Visibility.Collapsed;
        if (me == "" || _lbBase == null) return;
        var row = _lbRows.FirstOrDefault(r => string.Equals(r.Name, me, StringComparison.OrdinalIgnoreCase))
                  ?? await LeaderboardService.PlayerAsync(_lbBase, _lbRegion, _lbTeam, _lbView, _lbSort, _lbSeason, me);
        LbMeText.Text = row != null
            ? Loc.T("lb_me", row.Name, row.Rank.ToString("N0"), _lbTotal.ToString("N0"), row.Rating.ToString("N0"))
            : Loc.T("lb_me_none", me);
        LbMeCard.Visibility = Visibility.Visible;
    }

    private void RenderLeaderboard()
    {
        var me = MyAccountName;
        var filter = LbSearchBox.Text.Trim();
        var rows = _lbRows.ToList();
        if (_lbFound != null && rows.All(r => r.Rank != _lbFound.Rank)) rows.Add(_lbFound);
        foreach (var r in rows) { r.IsMe = me != "" && string.Equals(r.Name, me, StringComparison.OrdinalIgnoreCase); r.IsFriend = !r.IsMe && IsFriend(r.Name); }
        if (filter != "") rows = rows.Where(r => r.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        rows = rows.OrderBy(r => r.Rank).ToList();
        LbList.ItemsSource = rows;
        LbHead.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        LbEmpty.Text = filter != "" ? Loc.T("lb_search_none", filter) : Loc.T("lb_empty");
        LbEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LbMoreButton.Visibility = filter == "" && _lbRows.Count < Math.Min(_lbTotal, 500) ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Klick auf einen Namen: Flüstern, Freund hinzufügen oder entfernen (wie in der Freundesliste).</summary>
    private void LbName_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string name } b || name == "") return;
        ShowPlayerMenu(name, b);
    }

    private async void LbMore_Click(object sender, RoutedEventArgs e)
    {
        LbMoreButton.IsEnabled = false;
        try { await LoadLeaderboardAsync(false); }
        finally { LbMoreButton.IsEnabled = true; }
    }

    private void LbSearchBox_TextChanged(object sender, TextChangedEventArgs e) { _lbFound = null; RenderLeaderboard(); }

    private async void LbSearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await SearchLeaderboardAsync();
    }

    private async void LbSearch_Click(object sender, RoutedEventArgs e) => await SearchLeaderboardAsync();

    /// <summary>Nicht unter den geladenen Zeilen? Dann den Server nach genau diesem Namen fragen.</summary>
    private async Task SearchLeaderboardAsync()
    {
        var name = LbSearchBox.Text.Trim();
        if (name == "" || _lbBase == null) return;
        if (_lbRows.Any(r => r.Name.Contains(name, StringComparison.OrdinalIgnoreCase))) { RenderLeaderboard(); return; }
        _lbFound = await LeaderboardService.PlayerAsync(_lbBase, _lbRegion, _lbTeam, _lbView, _lbSort, _lbSeason, name);
        RenderLeaderboard();
    }
}
