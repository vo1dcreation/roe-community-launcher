using System.Windows;
using System.Windows.Controls;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Roadmap: Bugs und Ideen der Spieler (mit Abstimmung und Kommentaren), was geplant ist und was erledigt ist.
/// Lesen geht ohne Konto; Vorschlagen, Abstimmen und Kommentieren mit dem auf der Spielen-Seite gewählten Konto.
/// </summary>
public partial class MainWindow
{
    private string _rmView = "ideas", _rmType = "all", _rmOrder = "top";
    private List<RmItem> _rmItems = new();
    private RmItem? _rmCurrent;
    private bool _rmReady;
    private int _rmListReq, _rmOpenReq;   // nur die Antwort auf die neueste Anfrage zählt

    private void InitRoadmap()
    {
        ApplyRoadmapEnabled();
        SetRmTabTexts(null);
        _rmReady = true;
    }

    /// <summary>Menüpunkt je nach Einstellung „Community-Funktionen“ zeigen oder verbergen.</summary>
    private void ApplyRoadmapEnabled()
    {
        var on = RoadmapService.Enabled(_cfg.SupportUrl);
        RoadmapTop.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on && _page == "roadmap") ShowPage("play");
    }

    private RmIdentity? RmWho => RoadmapService.Identity(SelectedServer?.Address, (AccountBox.SelectedItem as AccountItem)?.Account);

    private async void RoadmapNav_Click(object sender, RoutedEventArgs e)
    {
        ShowPage("roadmap");
        await LoadRoadmapAsync();
    }

    private void SetRmTabTexts(Dictionary<string, int>? counts)
    {
        object T(string icon, string key, string view)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(new TextBlock { Text = icon, Style = (Style)FindResource("Icon"), FontSize = 12, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
            var caption = Loc.T(key).ToUpper(UiCulture);
            p.Children.Add(new TextBlock { Text = counts != null && counts.TryGetValue(view, out var n) ? $"{caption}  {n}" : caption, VerticalAlignment = VerticalAlignment.Center });
            return p;
        }
        RmTabIdeas.Content = T("\uf0eb", "rm_tab_ideas", "ideas");
        RmTabRoadmap.Content = T("\uf018", "rm_tab_roadmap", "roadmap");
        RmTabDone.Content = T("\uf00c", "rm_tab_done", "done");
    }

    private async Task LoadRoadmapAsync(int? select = null)
    {
        if (!RoadmapService.Enabled(_cfg.SupportUrl)) return;
        var req = ++_rmListReq;
        var res = await RoadmapService.ListAsync(_cfg.SupportUrl, _rmView, _rmType, _rmOrder, RmWho);
        if (req != _rmListReq) return;   // inzwischen neu angefragt (Reiter, Art, Reihenfolge)
        if (res == null)
        {
            RmList.ItemsSource = null; RmEmpty.Text = Loc.T("rm_err_offline"); RmEmpty.Visibility = Visibility.Visible;
            return;
        }
        _rmItems = res.Value.Items;
        SetRmTabTexts(res.Value.Counts);
        RmList.ItemsSource = _rmItems;
        RmEmpty.Text = Loc.T(_rmView == "ideas" ? "rm_empty_ideas" : _rmView == "roadmap" ? "rm_empty_roadmap" : "rm_empty_done");
        RmEmpty.Visibility = _rmItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RmOrderPanel.Visibility = _rmView == "ideas" ? Visibility.Visible : Visibility.Collapsed;
        if (select is { } id) await OpenRmItemAsync(id);
        else if (_rmCurrent != null && RmCompose.Visibility != Visibility.Visible && _rmItems.All(i => i.Id != _rmCurrent.Id)) ShowRmPanel("pick");
    }

    private async void RmView_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string v }) _rmView = v;
        if (_rmReady) await LoadRoadmapAsync();
    }

    private async void RmType_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string v }) _rmType = v;
        if (_rmReady) await LoadRoadmapAsync();
    }

    private async void RmOrder_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string v }) _rmOrder = v;
        if (_rmReady) await LoadRoadmapAsync();
    }

    private void ShowRmPanel(string which)
    {
        RmPick.Visibility = which == "pick" ? Visibility.Visible : Visibility.Collapsed;
        RmDetail.Visibility = which == "detail" ? Visibility.Visible : Visibility.Collapsed;
        RmCompose.Visibility = which == "compose" ? Visibility.Visible : Visibility.Collapsed;
        if (which != "detail") _rmCurrent = null;
    }

    private async void RmItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int id }) await OpenRmItemAsync(id);
    }

    private async Task OpenRmItemAsync(int id)
    {
        var req = ++_rmOpenReq;
        var res = await RoadmapService.GetAsync(_cfg.SupportUrl, id, RmWho);
        if (req != _rmOpenReq) return;   // inzwischen ein anderer Eintrag angeklickt
        if (res == null) { ShowRmPanel("pick"); RmPick.Text = Loc.T("rm_err_gone"); return; }
        var (item, comments) = res.Value;
        _rmCurrent = item;
        ShowRmPanel("detail");
        RmStatusText.Text = item.StatusText.ToUpperInvariant(); RmStatusChip.Background = item.StatusBrush;
        RmTypeText.Text = item.TypeText.ToUpperInvariant(); RmTypeChip.Background = item.TypeBrush;
        RmTitle.Text = item.Title;
        RmMeta.Text = item.Version != "" ? $"{Loc.T("rm_version_meta", item.Version)} · {Dates.Day(item.Created)}" : $"{Bidi.Name(item.Author)} · {Bidi.Mark()}{Dates.Day(item.Created)}";
        RmBody.Text = item.Body;
        RmBody.Visibility = item.Body == "" ? Visibility.Collapsed : Visibility.Visible;
        UpdateRmVote();
        RmCommentsHead.Text = Loc.T("rm_comments_head", comments.Count).ToUpperInvariant();
        RmComments.ItemsSource = comments;
        RmNoComments.Visibility = comments.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var who = RmWho;
        RmHint.Text = Loc.T("rm_need_account");
        RmHint.Visibility = who == null ? Visibility.Visible : Visibility.Collapsed;
        RmCommentBox.IsEnabled = RmCommentButton.IsEnabled = RmUp.IsEnabled = RmDown.IsEnabled = who != null;
        RmCommentBox.Text = "";
    }

    private void UpdateRmVote()
    {
        if (_rmCurrent == null) return;
        RmScore.Text = _rmCurrent.ScoreText;
        RmUpIcon.Foreground = _rmCurrent.UpBrush;
        RmDownIcon.Foreground = _rmCurrent.DownBrush;
    }

    private async void RmVote_Click(object sender, RoutedEventArgs e)
    {
        var who = RmWho;
        if (_rmCurrent == null || who == null || sender is not Button { Tag: string t } || !int.TryParse(t, out var dir)) return;
        var item = _rmCurrent;   // während des Wartens kann ein anderer Eintrag (oder keiner) offen sein
        var value = item.MyVote == dir ? 0 : dir;   // zweiter Klick nimmt die Stimme zurück
        RmUp.IsEnabled = RmDown.IsEnabled = false;
        try
        {
            var err = await RoadmapService.VoteAsync(_cfg.SupportUrl, who, item.Id, value);
            if (err != "") { if (_rmCurrent == item) { RmHint.Text = err; RmHint.Visibility = Visibility.Visible; } return; }
            item.Score += value - item.MyVote;
            item.MyVote = value;
            if (_rmCurrent == item) UpdateRmVote();
            await LoadRoadmapAsync();
        }
        finally { RmUp.IsEnabled = RmDown.IsEnabled = true; }
    }

    private async void RmComment_Click(object sender, RoutedEventArgs e)
    {
        var who = RmWho;
        var text = RmCommentBox.Text.Trim();
        if (_rmCurrent == null || who == null || text.Length < 2) return;
        var item = _rmCurrent;   // während des Wartens kann ein anderer Eintrag (oder keiner) offen sein
        var open = _rmOpenReq;
        RmCommentButton.IsEnabled = false;
        try
        {
            var err = await RoadmapService.CommentAsync(_cfg.SupportUrl, who, item.Id, text);
            if (err != "") { if (_rmCurrent == item) { RmHint.Text = err; RmHint.Visibility = Visibility.Visible; } return; }
            if (_rmCurrent == item && open == _rmOpenReq) await OpenRmItemAsync(item.Id);
            await LoadRoadmapAsync();
        }
        finally { RmCommentButton.IsEnabled = true; }
    }

    private void RmSuggest_Click(object sender, RoutedEventArgs e)
    {
        ShowRmPanel("compose");
        RmNewError.Visibility = Visibility.Collapsed;
        var who = RmWho;
        RmNewHint.Text = who == null ? Loc.T("rm_need_account") : Loc.T("rm_suggest_hint", who.Name);
        RmNewSend.IsEnabled = who != null;
        RmNewTitle.Focus();
    }

    private void RmNewCancel_Click(object sender, RoutedEventArgs e) => ShowRmPanel("pick");

    private async void RmNewSend_Click(object sender, RoutedEventArgs e)
    {
        var who = RmWho;
        if (who == null) return;
        var title = RmNewTitle.Text.Trim();
        if (title.Length < 4) { RmNewError.Text = Loc.T("rm_err_title"); RmNewError.Visibility = Visibility.Visible; return; }
        RmNewSend.IsEnabled = false;
        try
        {
            var err = await RoadmapService.CreateAsync(_cfg.SupportUrl, who, RmNewBug.IsChecked == true ? "bug" : "idea", title, RmNewBody.Text.Trim());
            if (err != "") { RmNewError.Text = err; RmNewError.Visibility = Visibility.Visible; return; }
            RmNewTitle.Text = ""; RmNewBody.Text = "";
            // Neue Einträge stehen unter „Bugs & Ideen“, neueste zuerst
            _rmReady = false;
            foreach (var rb in RmOrderPanel.Children.OfType<RadioButton>()) rb.IsChecked = (string)rb.Tag == "new";
            RmTabIdeas.IsChecked = true;
            _rmOrder = "new"; _rmView = "ideas"; _rmReady = true;
            await LoadRoadmapAsync();
            if (_rmItems.FirstOrDefault(i => i.Title == title && i.Author == who.Name) is { } mine) await OpenRmItemAsync(mine.Id);
            else ShowRmPanel("pick");
        }
        finally { RmNewSend.IsEnabled = true; }
    }
}
