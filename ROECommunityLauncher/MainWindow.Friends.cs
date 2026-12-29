using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Freundesliste und Chat (Server mit VERSION friends=1 chat=1). Konto und Server sind die auf der Spielen-Seite gewählten.
/// Zwei Ansichten mit gemeinsamem Stand: die Seite „Freunde“ und die einklappbare Freundesleiste rechts
/// (auf jeder Seite erreichbar). Offen: Chat alle 3 s, Freunde alle 10 s. Sonst (auch minimiert) alle 25 s, damit
/// Flüsternachrichten den Launcher erreichen (der Server zählt ihn 30 s nach der letzten Anfrage als offen) und die
/// Taskleiste blinken kann. Chatverlauf wahlweise lokal gespeichert (ChatHistory).
/// </summary>
public partial class MainWindow
{
    private sealed record SocialContext(string Key, string Ip, string Folder, string Token, string Name, string Server);

    private readonly DispatcherTimer _chatTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private DateTime _quietPollAt;
    private readonly DispatcherTimer _socialTimer = new() { Interval = TimeSpan.FromSeconds(25) };
    private SocialContext? _social;
    private SocialClient.Features _feat = new(false, false);
    private SocialClient.FriendList? _friends;
    private readonly List<SocialClient.ChatLine> _chat = new();
    private readonly Dictionary<string, int> _unread = new(StringComparer.OrdinalIgnoreCase);
    private int _worldUnread;
    private string _historyKey = "";
    private long _chatCursor;
    private bool _chatLoaded, _chatGap, _socialBusy, _chatBusy, _socialRerun;
    private string _channel = "";   // "" = World, sonst der Name des Gesprächspartners
    private string _myName = "";
    private string _spTab = "list";
    private DateTime _friendsAt = DateTime.MinValue;
    private readonly Dictionary<string, (string Ip, DateTime At)> _ipCache = new();   // 5 Minuten, danach neu auflösen

    private bool PageOpen => FriendsPage.Visibility == Visibility.Visible;
    private bool PanelOpen => SocialPanel.Visibility == Visibility.Visible;
    private bool FriendsVisible => PageOpen || PanelOpen;
    /// <summary>Sieht der Spieler den Chat gerade (Seite oder Leiste mit Chat-Reiter)?</summary>
    private bool ChatOnScreen => PageOpen || (PanelOpen && _spTab == "chat");

    private AvatarService _avatars = null!;
    private string AvServer => SelectedServer?.Address ?? "";

    /// <summary>Eigenen Avatar ändern (Kopf der Freundesleiste, Einstellungen).</summary>
    private async void SpAvatar_Click(object sender, RoutedEventArgs e)
    {
        if (_social == null || _social.Token == "" || !ReportService.Configured(_cfg.SupportUrl)) { Dlg.Show(this, Loc.T("av_need_account"), Loc.T("av_title"), MessageBoxButton.OK, MessageBoxImage.Information); return; }
        await RewardService.PrepareAvatarsAsync(_cfg.SupportUrl);
        if (_social == null || _social.Token == "") return;
        var name = _myName != "" ? _myName : _social.Name;
        new AvatarWindow(this, _avatars, AvServer, name, _social.Token, _myOwned).ShowDialog();
        UpdateFriendsBadge();
    }

    private void InitFriends()
    {
        _avatars = new AvatarService(_cfg.SupportUrl);
        _avatars.Changed += () => Dispatcher.BeginInvoke(() => { RenderAllSocial(); UpdateFriendsBadge(); RefreshAvatarViews(); });
        _chatTimer.Tick += async (_, _) => { if (!Away) await PollSocialAsync(FriendsVisible); };
        _socialTimer.Tick += async (_, _) =>
        {
            // Spielmodus: Spiel läuft, Launcher im Hintergrund und keine Hinweise beim Spielen → nur jede Minute
            if (_gameRunning && Away && !_u.NotifyWhilePlaying && DateTime.UtcNow - _quietPollAt < TimeSpan.FromSeconds(60)) return;
            _quietPollAt = DateTime.UtcNow;
            if (!FriendsVisible || Away) await PollSocialAsync(false);
        };
        _socialTimer.Start();
        StateChanged += async (_, _) => { if (WindowState != WindowState.Minimized) await PollSocialAsync(FriendsVisible); };
        Loc.Changed += RenderAllSocial;
        Loc.Changed += UpdatePillChevron;
        UpdatePillChevron();
        // Zurück im Launcher: das sichtbare Gespräch ist jetzt gelesen
        Activated += (_, _) => { if (!IsInitialized) return; MarkChannelRead(); RenderChannels(); UpdateFriendsBadge(); };
        OnReady(async () => await PollSocialAsync(false, forceFriends: true));
    }

    private void RenderAllSocial() { RenderFriends(); RenderChannels(); RenderChat(); UpdateFriendsBadge(); }

    private void OnFriendsPageShown(bool shown)
    {
        if (!IsInitialized) return;
        if (shown && PanelOpen) SetPanel(false);   // nicht beides zugleich
        OnSocialViewChanged();
    }

    private void OnSocialViewChanged()
    {
        if (FriendsVisible)
        {
            _chatTimer.Start();
            MarkChannelRead();
            RenderAllSocial();
            _ = PollSocialAsync(true, forceFriends: true);
        }
        else _chatTimer.Stop();
    }

    private void FriendsNav_Click(object sender, RoutedEventArgs e) => ShowPage("friends");

    // ---------- Freundesleiste rechts ----------
    private void SocialPill_Click(object sender, RoutedEventArgs e) => SetPanel(!PanelOpen);

    private void SetPanel(bool open)
    {
        SocialPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        UpdatePillChevron();   // für rechts nach links gespiegelt
        OnSocialViewChanged();
        if (open) (_spTab == "chat" ? (Control)SpChatInput : _spTab == "add" ? SpAddBox : SpSearch).Focus();
    }

    /// <summary>Pfeil am Knopf: in Arabisch (rechts nach links) gespiegelt, wie beim Blättern der News.</summary>
    private void UpdatePillChevron() =>
        SocialPillChevron.Text = PanelOpen != (Loc.I.Flow == FlowDirection.RightToLeft) ? "\uf054" : "\uf053";

    private void SpTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string t }) ShowSpTab(t);
    }

    private void ShowSpTab(string tab)
    {
        _spTab = tab;
        SpTabList.IsChecked = tab == "list"; SpTabChat.IsChecked = tab == "chat"; SpTabAdd.IsChecked = tab == "add";
        SpListView.Visibility = tab == "list" ? Visibility.Visible : Visibility.Collapsed;
        SpChatView.Visibility = tab == "chat" ? Visibility.Visible : Visibility.Collapsed;
        SpAddView.Visibility = tab == "add" ? Visibility.Visible : Visibility.Collapsed;
        MarkChannelRead();
        UpdateFriendsBadge();
        if (tab == "chat") RenderChat(scrollToEnd: true);
    }

    private void SpSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        SpSearchHint.Visibility = SpSearch.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        RenderPanelFriends();
    }

    /// <summary>Server oder Konto gewechselt: alles für den neuen Kontext neu laden.</summary>
    private void ResetSocial()
    {
        if (!IsInitialized) return;
        _social = null; _friends = null; _chat.Clear(); _unread.Clear(); _worldUnread = 0; _historyKey = "";
        _chatCursor = 0; _chatLoaded = false; _chatGap = false; _channel = ""; _myName = "";
        _friendsAt = DateTime.MinValue;
        RenderAllSocial();
        _ = PollSocialAsync(FriendsVisible, forceFriends: true);
    }

    /// <summary>Schlüssel des gerade gewählten Servers/Kontos, wie in <see cref="SocialContext.Key"/>.</summary>
    private string CurrentSocialKey()
    {
        var sv = SelectedServer; var acc = SelectedAccount?.Account;
        return sv == null || acc == null || acc.Token == "" ? "" : sv.Address + "|" + acc.Name;
    }

    private async Task<SocialContext?> SocialContextAsync()
    {
        var sv = SelectedServer; var acc = SelectedAccount?.Account;
        if (sv == null) return null;
        var host = PlayService.ServerHost(sv.Address);
        if (!_ipCache.TryGetValue(host, out var cached) || DateTime.UtcNow - cached.At > TimeSpan.FromMinutes(5))
        {
            var ips = await PlayService.ResolveIpsAsync(host);
            cached = (ips[0], DateTime.UtcNow);
            _ipCache[host] = cached;
        }
        var ip = cached.Ip;
        var folder = RoePaths.AccountFolder(sv.Address);
        _feat = await SocialClient.FeaturesAsync(ip, folder);
        FriendsNav.Visibility = _feat.Friends || _feat.Chat ? Visibility.Visible : Visibility.Collapsed;
        if (!_feat.Friends && !_feat.Chat) return null;
        if (acc == null || acc.Token == "") return new SocialContext("", ip, folder, "", "", sv.Label);
        return new SocialContext(sv.Address + "|" + acc.Name, ip, folder, acc.Token, acc.Name, sv.Label);
    }

    /// <summary>Ein Abfrage-Takt. visible: Seite oder Leiste offen (Chat jedes Mal, Freunde alle 10 s), sonst gedrosselt.</summary>
    private async Task PollSocialAsync(bool visible, bool forceFriends = false)
    {
        if (_socialBusy) return;
        _socialBusy = true;
        try
        {
            var ctx = await SocialContextAsync();
            if (ctx != null && ctx.Token != "" && ctx.Key != CurrentSocialKey()) { _socialRerun = true; return; }   // inzwischen anderes Konto
            if (ctx?.Key != _social?.Key && _social != null)
            {
                _friends = null; _chat.Clear(); _unread.Clear(); _worldUnread = 0; _historyKey = ""; _chatCursor = 0; _chatLoaded = false; _channel = "";
            }
            _social = ctx;
            SocialPill.Visibility = ctx != null && ctx.Token != "" ? Visibility.Visible : Visibility.Collapsed;
            if (ctx == null || ctx.Token == "")
            {
                if (ctx == null && PageOpen) ShowPage("play");   // dieser Server kann keine Freunde/Chat
                if (ctx == null && PanelOpen) SetPanel(false);
                ShowSocialProblem(ctx == null ? "" : Loc.T("fr_need_account"));
                return;
            }
            FriendsAs.Text = Loc.T("fr_as", Bidi.Name(ctx.Name), Bidi.Ltr(ctx.Server));
            // Sichtbar alle 10 s; sonst alle 25 s, wenn Hinweise eingeschaltet sind (auch minimiert oder im Infobereich), sonst 60 s
            var friendsDue = forceFriends || DateTime.UtcNow - _friendsAt > TimeSpan.FromSeconds(visible ? 10 : NotifyAny ? 20 : 60);
            if (_feat.Friends && friendsDue && (!Away || NotifyAny))
            {
                var before = _friends;
                var fresh = await SocialClient.FriendsAsync(ctx.Ip, ctx.Folder, ctx.Token);
                if (ctx.Key != CurrentSocialKey()) { _socialRerun = true; return; }   // inzwischen anderes Konto: Ergebnis verwerfen
                _friends = fresh;
                NotifyFriendChanges(before, _friends);
                _friendsAt = DateTime.UtcNow;
                RenderFriends();
            }
            if (_feat.Chat) await PollChatAsync(ctx);
            ShowSocialProblem("");
            UpdateFriendsBadge();
        }
        catch (Exception ex)
        {
            Services.Log.Write("social: " + ex.Message);
            ShowSocialProblem(RestartLikely ? Loc.T("stat_restarting")
                : ex is InvalidOperationException or TimeoutException ? ex.Message : Loc.T("fr_err_offline_server"));
        }
        finally
        {
            _socialBusy = false;
            if (_socialRerun) { _socialRerun = false; _ = PollSocialAsync(FriendsVisible, forceFriends: true); }
        }
    }

    private async Task PollChatAsync(SocialContext ctx)
    {
        if (_chatBusy) return;
        _chatBusy = true;
        try
        {
            bool first = !_chatLoaded, added = false, whisperIn = false, newAny = false;
            if (first && _historyKey != ctx.Key)
            {
                // Gespeicherten Verlauf (World und Flüstern) zuerst einlesen; der Server liefert danach nur die neuesten Zeilen
                _historyKey = ctx.Key;
                if (_u.ChatStore)
                {
                    var stored = ChatHistory.Load(ctx.Key);
                    _chat.AddRange(stored.Where(h => _chat.All(c => c.Id != h.Id))); added = true;
                    Services.Log.Write($"chat: {stored.Count} lines from this PC (world {stored.Count(l => l.Channel == "world")})");
                }
            }
            for (int i = 0; i < 5; i++)
            {
                var page = await SocialClient.ChatAsync(ctx.Ip, ctx.Folder, ctx.Token, _chatCursor);
                if (ctx.Key != CurrentSocialKey()) { _socialRerun = true; return; }   // inzwischen anderes Konto: Seite verwerfen
                if (page.Name != "") _myName = page.Name;
                if (first && i == 0)
                    Services.Log.Write($"chat: first load {page.Lines.Count} lines (world {page.Lines.Count(l => l.Channel == "world")}, whisper {page.Lines.Count(l => l.Channel == "whisper")}), more={page.More}, gap={page.Gap}");
                if (page.Gap && _chatLoaded) _chatGap = true;
                var known = new HashSet<long>(_chat.Select(l => l.Id));
                foreach (var l in page.Lines.Where(l => !known.Contains(l.Id)))
                {
                    _chat.Add(l);
                    added = true;
                    newAny = true;
                    if (first || l.Own || IsHidden(l.From)) continue;
                    // Ungelesen: eingehende Nachrichten, die man gerade nicht vor sich hat
                    if (l.Channel == "whisper" && !(ChatOnScreen && IsActive && _channel.Equals(l.From, StringComparison.OrdinalIgnoreCase)))
                    {
                        _unread[l.From] = _unread.GetValueOrDefault(l.From) + 1;
                        whisperIn = true;
                    }
                    else if (l.Channel == "world" && !(ChatOnScreen && _channel == ""))
                        _worldUnread++;
                    if (l.Channel == "world" && IsMention(l)) NotifyMention(l);
                }
                _chatCursor = page.Cursor;
                _chatLoaded = true;
                if (!page.More) break;
            }
            TrimChat();
            if (newAny && _u.ChatStore) ChatHistory.Save(ctx.Key, _chat);
            if (whisperIn && _u.ChatFlash) TaskbarFlash.Start(this);
            if (added || first) { RenderChannels(); RenderChat(); UpdateFriendsBadge(); }
        }
        finally { _chatBusy = false; }
    }

    /// <summary>Nach Id sortieren (wächst auch über Server-Neustarts), World höchstens 300, Flüstern höchstens 1000 Zeilen.</summary>
    private void TrimChat()
    {
        _chat.Sort((a, b) => a.Id.CompareTo(b.Id));
        void Cap(string channel, int max)
        {
            var n = _chat.Count(l => l.Channel == channel) - max;
            for (int i = 0; i < _chat.Count && n > 0; i++)
                if (_chat[i].Channel == channel) { _chat.RemoveAt(i--); n--; }
        }
        Cap("world", 300);
        Cap("whisper", 1000);
    }

    /// <summary>Das gerade sichtbare Gespräch gilt als gelesen.</summary>
    private void MarkChannelRead()
    {
        if (!ChatOnScreen) return;
        if (_channel == "") _worldUnread = 0; else _unread.Remove(_channel);
    }

    private void ShowSocialProblem(string text)
    {
        foreach (var t in new[] { FriendsProblem, SpProblem })
        {
            t.Text = text;
            t.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        }
        FriendsBody.IsEnabled = _social?.Token is { Length: > 0 };
        if (_social == null || _social.Token == "") FriendsAs.Text = Loc.T("fr_intro");
    }

    private void UpdateFriendsBadge()
    {
        if (!IsInitialized) return;
        int req = _friends?.RequestsIn.Count ?? 0, unread = _unread.Values.Sum(), n = req + unread;
        SocialPillBadge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        SocialPillBadgeText.Text = n > 99 ? "99+" : n.ToString();
        // Menüpunkt „Freunde & Chat“: Anfragen, Flüstern und (wenn gewünscht) neue World-Nachrichten
        var navN = n + (_u.ChatWorldHint ? _worldUnread : 0);
        FriendsBadge.Visibility = navN > 0 ? Visibility.Visible : Visibility.Collapsed;
        FriendsBadgeText.Text = navN > 99 ? "99+" : navN.ToString();
        SpChatBadge.Visibility = unread > 0 ? Visibility.Visible : Visibility.Collapsed;
        SpChatBadgeText.Text = unread > 99 ? "99+" : unread.ToString();
        // World-Chat: nur ein Punkt, keine Zahl (sonst stünde dort ständig etwas)
        var worldDot = _u.ChatWorldHint && _worldUnread > 0 && unread == 0 ? Visibility.Visible : Visibility.Collapsed;
        SpChatDot.Visibility = worldDot;
        SocialPillDot.Visibility = worldDot == Visibility.Visible && n == 0 ? Visibility.Visible : Visibility.Collapsed;
        SpReqBadge.Visibility = req > 0 ? Visibility.Visible : Visibility.Collapsed;
        SpReqBadgeText.Text = req.ToString();
        var online = _friends?.Friends.Count(f => f.Online) ?? 0;
        SocialPillCount.Text = online.ToString();
        var name = _myName != "" ? _myName : _social?.Name ?? "";
        if (name == "") { SocialPillInitial.Text = SpInitial.Text = "?"; SocialPillAvatar.Fill = SpAvatar.Fill = new SolidColorBrush(Color.FromRgb(0x2A, 0x37, 0x46)); }
        else
        {
            SocialPillInitial.Text = SpInitial.Text = "";
            SocialPillAvatar.Fill = SpAvatar.Fill = new ImageBrush(_avatars.For(AvServer, name)) { Stretch = Stretch.UniformToFill };
        }
        SpName.Text = name;
        SpStatus.Text = _social == null ? "" : Loc.T("sp_me_status", Bidi.Ltr(_social.Server));
    }

    private bool IsHidden(string name) => _u.HiddenPlayers.Any(h => h.Equals(name, StringComparison.OrdinalIgnoreCase));

    private bool IsFriend(string name) => _friends?.Friends.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) == true;

    // ---------- Freundesliste: Seite ----------
    private void RenderFriends()
    {
        if (!IsInitialized) return;
        RenderPanelFriends();
        RenderPanelAdd();
        FriendsHost.Children.Clear();
        AddFriendButtonsEnabled(_feat.Friends);
        var list = _friends;
        if (!_feat.Friends) { FriendsHost.Children.Add(FrMuted(Loc.T("fr_no_friends_feature"))); return; }
        if (list == null) { FriendsHost.Children.Add(FrMuted(Loc.T("fr_loading"))); return; }

        AddRequestsIn(FriendsHost, list);
        FriendsHost.Children.Add(FrSection(Loc.T("fr_friends", list.Friends.Count.ToString(), list.Limit.ToString())));
        if (list.Friends.Count == 0) FriendsHost.Children.Add(FrMuted(Loc.T("fr_none")));
        foreach (var f in list.Friends.OrderBy(f => f.State == "offline" && !f.Launcher ? 1 : 0).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
        {
            var buttons = new List<UIElement>();
            if (ProfileOn) buttons.Add(FrIconButton("\uf2bb", Loc.T("prf_view"), () => OpenProfileAsync(f.Name)));
            if (_feat.Chat) buttons.Add(FrIconButton("", Loc.T("fr_whisper"), () => { OpenChannel(f.Name); return Task.CompletedTask; }));
            if (_feat.Chat) buttons.Add(FrIconButton("", Loc.T("lg_ch_menu"), () => ChallengeAsync(f.Name)));
            buttons.Add(FrIconButton("", Loc.T("fr_remove"), () => ConfirmRemoveAsync(f.Name)));
            FriendsHost.Children.Add(FrRow(f.Name, FriendState(f), StateBrush(f), buttons.ToArray()));
        }
        AddRequestsOutAndHidden(FriendsHost, list);
    }

    private void AddRequestsIn(Panel host, SocialClient.FriendList list)
    {
        if (list.RequestsIn.Count == 0) return;
        host.Children.Add(FrSection(Loc.T("fr_requests_in", list.RequestsIn.Count.ToString())));
        foreach (var n in list.RequestsIn)
            host.Children.Add(FrRow(n, Loc.T("fr_wants"), Brushes.Orange,
                FrIconButton("", Loc.T("fr_accept"), async () => await FriendActionAsync("accept", n)),
                FrIconButton("", Loc.T("fr_decline"), async () => await FriendActionAsync("decline", n))));
    }

    private void AddRequestsOutAndHidden(Panel host, SocialClient.FriendList? list)
    {
        if (list?.RequestsOut.Count > 0)
        {
            host.Children.Add(FrSection(Loc.T("fr_requests_out")));
            foreach (var n in list.RequestsOut) host.Children.Add(FrRow(n, Loc.T("fr_waiting"), Brushes.Gray));
        }
        if (_u.HiddenPlayers.Count > 0)
        {
            host.Children.Add(FrSection(Loc.T("fr_hidden")));
            foreach (var n in _u.HiddenPlayers.ToList())
                host.Children.Add(FrRow(n, Loc.T("fr_hidden_note"), Brushes.Gray,
                    FrIconButton("", Loc.T("fr_unhide"), () => { SetHidden(n, false); return Task.CompletedTask; })));
        }
    }

    private async Task ConfirmRemoveAsync(string name)
    {
        if (Dlg.Show(this, Loc.T("fr_remove_confirm", name), Loc.T("fr_title"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            await FriendActionAsync("remove", name);
    }

    // ---------- Freundesleiste: Freunde nach Status gruppiert, mit Suche ----------
    private static readonly string[] Groups = { "match", "room", "searching", "lobby", "launcher", "offline" };

    private static string GroupOf(SocialClient.Friend f) => f.State == "offline" ? (f.Launcher ? "launcher" : "offline") : f.State;

    private void RenderPanelFriends()
    {
        if (!IsInitialized) return;
        SpFriendsHost.Children.Clear();
        var list = _friends;
        if (!_feat.Friends) { SpFriendsHost.Children.Add(FrMuted(Loc.T("fr_no_friends_feature"))); return; }
        if (list == null) { SpFriendsHost.Children.Add(FrMuted(Loc.T("fr_loading"))); return; }
        var q = SpSearch.Text.Trim();
        if (q == "") AddRequestsIn(SpFriendsHost, list);
        var shown = list.Friends.Where(f => q == "" || f.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        if (list.Friends.Count == 0) { SpFriendsHost.Children.Add(FrMuted(Loc.T("fr_none"))); return; }
        if (shown.Count == 0) { SpFriendsHost.Children.Add(FrMuted(Loc.T("sp_no_match", q))); return; }
        foreach (var g in Groups)
        {
            var members = shown.Where(f => GroupOf(f) == g).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
            if (members.Count == 0) continue;
            SpFriendsHost.Children.Add(FrSection(Loc.T("sp_group_" + g) + "  " + members.Count));
            foreach (var f in members) SpFriendsHost.Children.Add(PanelFriendRow(f));
        }
    }

    private FrameworkElement PanelFriendRow(SocialClient.Friend f)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(Avatar(f.Name, StateBrush(f), 32));
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        text.Children.Add(new TextBlock { Text = f.Name, FontWeight = FontWeights.Bold, FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis,
                                          Foreground = f.State == "offline" && !f.Launcher ? (Brush)FindResource("MutedBrush") : Brushes.White });
        text.Children.Add(new TextBlock { Text = FriendState(f), FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (Brush)FindResource("MutedBrush") });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        var b = new Button { Content = grid, Style = (Style)FindResource("SpRow"), Margin = new Thickness(0, 0, 0, 2), ToolTip = Loc.T(_feat.Chat ? "sp_row_tip" : "sp_row_tip_nochat") };
        System.Windows.Automation.AutomationProperties.SetName(b, f.Name + ", " + FriendState(f));
        if (_feat.Chat) b.Click += (_, _) => OpenChannel(f.Name);
        var menu = new ContextMenu();
        if (ProfileOn) menu.Items.Add(ProfileMenuEntry(f.Name));
        if (_feat.Chat) menu.Items.Add(MenuEntry("\uf075", Loc.T("fr_whisper"), () => OpenChannel(f.Name)));
        if (_feat.Chat) menu.Items.Add(MenuEntry("\uf522", Loc.T("lg_ch_menu"), async () => await ChallengeAsync(f.Name)));
        menu.Items.Add(MenuEntry("\uf235", Loc.T("fr_remove"), async () => await ConfirmRemoveAsync(f.Name)));
        b.ContextMenu = menu;
        if (!ProfileOn) return b;
        // Profil-Knopf rechts in der Zeile (eigener Knopf neben der Zeile, nicht darin)
        var host = new Grid();
        grid.Margin = new Thickness(0, 0, 38, 0);
        host.Children.Add(b);
        var name = f.Name;
        var pb = new Button { Width = 30, Height = 30, Padding = new Thickness(0), Margin = new Thickness(0, 0, 8, 2), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                              ToolTip = Loc.T("prf_view"), Content = new TextBlock { Text = "\uf2bb", Style = (Style)FindResource("Icon"), FontSize = 13, Margin = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Center } };
        System.Windows.Automation.AutomationProperties.SetName(pb, Loc.T("prf_view") + ": " + name);
        pb.Click += (_, _) => { SetPanel(false); _ = OpenProfileAsync(name); };
        host.Children.Add(pb);
        return host;
    }

    private Grid Avatar(string name, Brush dot, double size)
    {
        var g = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        g.Children.Add(new Rectangle { Fill = new ImageBrush(_avatars.For(AvServer, name)) { Stretch = Stretch.UniformToFill }, RadiusX = size * 0.18, RadiusY = size * 0.18 });
        g.Children.Add(new Ellipse { Width = size * 0.32, Height = size * 0.32, Fill = dot, Stroke = new SolidColorBrush(Color.FromRgb(0x0B, 0x11, 0x18)), StrokeThickness = 2,
                                     HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom });
        return g;
    }

    private void RenderPanelAdd()
    {
        if (!IsInitialized) return;
        SpAddHost.Children.Clear();
        if (_friends != null) AddRequestsIn(SpAddHost, _friends);
        AddRequestsOutAndHidden(SpAddHost, _friends);
    }

    private void AddFriendButtonsEnabled(bool on) { FriendAddBox.IsEnabled = on; FriendAddButton.IsEnabled = on; SpAddBox.IsEnabled = on; }

    private string FriendState(SocialClient.Friend f)
    {
        if ((f.State is "lobby" || (f.State == "offline" && f.Launcher)) && _solPlaying.ContainsKey(f.Name)) return Loc.T("fr_st_solitaire") + (IsAway(f) ? " · " + Loc.T("fr_st_away") : "");
        var s = f.State switch
        {
            "lobby" => Loc.T("fr_st_lobby"),
            "searching" => Loc.T("fr_st_searching"),
            "room" => f.Room != "" ? Loc.T("fr_st_room_named", f.Room) : Loc.T("fr_st_room"),
            "match" => string.Join(" · ", new[] { Loc.T(f.Custom ? "fr_st_match_custom" : "fr_st_match"), f.MapTitle, f.ModeTitle }.Where(x => x != "")),
            _ => Loc.T("fr_st_offline")
        };
        // Spiel aus, Launcher offen: für den Chat ist er erreichbar, also „Online · Launcher offen“ statt „Offline“
        if (f.State == "offline" && f.Launcher) s = Loc.T("fr_st_online") + " · " + Loc.T("fr_st_launcher");
        return IsAway(f) ? s + " · " + Loc.T("fr_st_away") : s;
    }

    /// <summary>Abwesend: nur bei jemandem, der gerade da ist (im Spiel oder mit offenem Launcher).</summary>
    private bool IsAway(SocialClient.Friend f) => (f.State != "offline" || f.Launcher) && _friendAway.Contains(f.Name);

    private Brush StateBrush(SocialClient.Friend f) => IsAway(f) ? new SolidColorBrush(Color.FromRgb(0xF2, 0xC1, 0x4E)) : f.State switch
    {
        "lobby" => new SolidColorBrush(Color.FromRgb(0x7F, 0xD6, 0xA0)),
        "searching" => new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0x00)),
        "room" => new SolidColorBrush(Color.FromRgb(0x8F, 0xB8, 0xE8)),
        "match" => new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D)),
        _ => f.Launcher ? new SolidColorBrush(Color.FromRgb(0x8F, 0xB8, 0xE8)) : new SolidColorBrush(Color.FromRgb(0x5C, 0x6B, 0x7A))
    };

    /// <summary>Menüeintrag mit Symbol im Launcher-Design. Ohne Aktion: nur Hinweistext.</summary>
    private MenuItem MenuEntry(string icon, string text, Action? act)
    {
        var mi = new MenuItem
        {
            Header = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 280 },
            Icon = new TextBlock { Text = icon, Style = (Style)FindResource("Icon"), FontSize = 13, Foreground = (Brush)FindResource("OrangeBrush"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0) }
        };
        if (act != null) mi.Click += (_, _) => act(); else mi.IsHitTestVisible = false;
        return mi;
    }

    private async Task<bool> FriendActionAsync(string action, string name)
    {
        var ctx = _social;
        if (ctx == null || ctx.Token == "") return false;
        FriendsStatus.Text = SpAddStatus.Text = "";
        try
        {
            var r = await SocialClient.FriendAsync(ctx.Ip, ctx.Folder, ctx.Token, action, name);
            if (ctx.Key != CurrentSocialKey()) return false;   // inzwischen anderes Konto: Ergebnis verwerfen
            if (r.Ok && r.List != null) { _friends = r.List; _friendsAt = DateTime.UtcNow; RenderFriends(); UpdateFriendsBadge(); }
            FriendsStatus.Text = SpAddStatus.Text = r.Ok ? Loc.T("fr_done_" + action, name) : r.Message;
            if (r.Ok) AddLog(Loc.T("fr_done_" + action, name));
            return r.Ok;
        }
        catch (Exception ex) { FriendsStatus.Text = SpAddStatus.Text = ex.Message; return false; }
    }

    private async void FriendAdd_Click(object sender, RoutedEventArgs e)
    {
        var box = (sender as FrameworkElement)?.Tag as string == "panel" ? SpAddBox : FriendAddBox;
        var name = box.Text.Trim();
        if (name == "") return;
        if (_myName != "" && name.Equals(_myName, StringComparison.OrdinalIgnoreCase)) { FriendsStatus.Text = SpAddStatus.Text = Loc.T("fr_err_you"); return; }
        FriendAddButton.IsEnabled = false;
        try { await FriendActionAsync("add", name); box.Clear(); }
        finally { FriendAddButton.IsEnabled = _feat.Friends; }
    }

    private void FriendAddBox_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) FriendAdd_Click(sender, e); }

    // ---------- Chat (Seite und Leiste) ----------
    private void OpenChannel(string name)
    {
        if (name != "" && _u.ClosedChats.Remove(name.ToLowerInvariant())) SettingsService.Save(_u);
        _channel = name;
        _chatGap = false;   // Kanal neu geöffnet: Lückenhinweis zurücknehmen
        if (name == "") _worldUnread = 0; else _unread.Remove(name);
        if (PanelOpen && _spTab != "chat") ShowSpTab("chat");
        UpdateFriendsBadge();
        RenderChannels();
        RenderChat(scrollToEnd: true);
        (PanelOpen ? SpChatInput : ChatInput).Focus();
    }

    private void RenderChannels()
    {
        if (!IsInitialized) return;
        var partners = _chat.Where(l => l.Channel == "whisper").Select(l => l.Own ? l.To : l.From)
            .Where(n => n != "" && !IsHidden(n)).Reverse().Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(n => !ChatClosed(n)).Take(8).ToList();
        if (_channel != "" && !partners.Contains(_channel, StringComparer.OrdinalIgnoreCase)) partners.Insert(0, _channel);
        foreach (var (host, group) in new[] { (ChannelHost, "chatch"), (SpChannelHost, "spchatch") })
        {
            host.Children.Clear();
            if (!_feat.Chat) continue;
            var w = _u.ChatWorldHint && _worldUnread > 0 && _channel != "" ? $" ({(_worldUnread > 99 ? "99+" : _worldUnread.ToString())})" : "";
            host.Children.Add(FrChip(Loc.T("chat_world") + w, "", _channel == "", group));
            foreach (var p in partners)
            {
                var n = _unread.GetValueOrDefault(p);
                host.Children.Add(FrChip(n > 0 ? $"{p} ({n})" : p, p, _channel.Equals(p, StringComparison.OrdinalIgnoreCase), group));
            }
        }
        var hint = _channel == "" ? Loc.T("chat_hint_world") : Loc.T("chat_hint_whisper", _channel);
        foreach (var h in new[] { ChatHint, SpChatHint }) { h.Text = hint; h.Foreground = (Brush)FindResource("MutedBrush"); }
    }

    private RadioButton FrChip(string text, string channel, bool on, string group)
    {
        var b = new RadioButton { Content = text, GroupName = group, IsChecked = on, Style = (Style)FindResource("LangChip"), Margin = new Thickness(0, 0, 8, 6) };
        if (channel != "") Ui.SetKeepCase(b, true);   // Kanal-Reiter bleiben wie geschrieben (Spielernamen)
        if (channel != "")
        {
            // Flüster-Chat: mit × schließen (Verlauf bleibt; eine neue Nachricht öffnet ihn wieder)
            var x = new TextBlock { Text = "\uf00d", Style = (Style)FindResource("Icon"), FontSize = 11, Margin = new Thickness(10, 0, -4, 0),
                Opacity = 0.6, Cursor = Cursors.Hand, ToolTip = Loc.T("chat_close"), Background = Brushes.Transparent };
            x.MouseEnter += (_, _) => x.Opacity = 1;
            x.MouseLeave += (_, _) => x.Opacity = 0.6;
            x.PreviewMouseLeftButtonDown += (_, e) => { e.Handled = true; CloseChannel(channel); };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(x);
            b.Content = row;
            b.Padding = new Thickness(0);
        }
        b.Click += (_, _) => OpenChannel(channel);
        return b;
    }

    private long LastWhisperAt(string name) =>
        _chat.Where(l => l.Channel == "whisper" && (l.Own ? l.To : l.From).Equals(name, StringComparison.OrdinalIgnoreCase))
             .Select(l => l.At).DefaultIfEmpty(0).Max();

    /// <summary>Geschlossen und seitdem keine neue Nachricht.</summary>
    private bool ChatClosed(string name) =>
        _u.ClosedChats.TryGetValue(name.ToLowerInvariant(), out var at) && LastWhisperAt(name) <= at;

    private void CloseChannel(string name)
    {
        _u.ClosedChats[name.ToLowerInvariant()] = LastWhisperAt(name);
        SettingsService.Save(_u);
        _unread.Remove(name);
        if (_channel.Equals(name, StringComparison.OrdinalIgnoreCase)) _channel = "";
        UpdateFriendsBadge();
        RenderChannels();
        RenderChat(scrollToEnd: true);
    }

    private void RenderChat(bool scrollToEnd = false)
    {
        if (!IsInitialized) return;
        var lines = _chat.Where(l => _channel == ""
                ? l.Channel == "world"
                : l.Channel == "whisper" && (l.From.Equals(_channel, StringComparison.OrdinalIgnoreCase) || l.To.Equals(_channel, StringComparison.OrdinalIgnoreCase)))
            .Where(l => l.Own || !IsHidden(l.From)).ToList();
        foreach (var (host, scroll) in new[] { (ChatHost, ChatScroll), (SpChatHost, SpChatScroll) })
        {
            bool atEnd = scrollToEnd || scroll.VerticalOffset >= scroll.ScrollableHeight - 4;
            host.Children.Clear();
            if (!_feat.Chat) { host.Children.Add(FrMuted(Loc.T("chat_no_feature"))); continue; }
            if (_chatGap) host.Children.Add(FrMuted(Loc.T("chat_gap")));
            if (lines.Count == 0) host.Children.Add(FrMuted(_chatLoaded ? Loc.T("chat_empty") : Loc.T("fr_loading")));
            SocialClient.ChatLine? prev = null;
            foreach (var l in lines) { host.Children.Add(ChatRow(l, prev)); prev = l; }
            var sc = scroll;
            if (atEnd) _ = Dispatcher.InvokeAsync(() => sc.ScrollToEnd(), DispatcherPriority.Background);
        }
    }

    /// <summary>
    /// Eine Chatzeile als Sprechblase: eigene rechts (orange, „Du“), andere links mit Namen. Folgen mehrere Zeilen
    /// desselben Absenders innerhalb von 2 Minuten, steht der Kopf (Name, Uhrzeit) nur über der ersten.
    /// </summary>
    private FrameworkElement ChatRow(SocialClient.ChatLine l, SocialClient.ChatLine? prev)
    {
        var muted = (Brush)FindResource("MutedBrush");
        bool own = l.Own;
        bool grouped = prev != null && prev.Own == own && prev.From.Equals(l.From, StringComparison.OrdinalIgnoreCase)
                       && prev.Channel == l.Channel && l.At - prev.At < 120;
        var box = new StackPanel { Margin = new Thickness(own ? 48 : 0, grouped ? 2 : 10, own ? 0 : 48, 0) };
        if (!grouped)
        {
            var head = new TextBlock { FontSize = 13, Margin = new Thickness(4, 0, 4, 3), HorizontalAlignment = own ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            head.Inlines.Add(new Run(Bidi.Name(own ? Loc.T("chat_you") : l.From))
            {
                FontWeight = FontWeights.Bold,
                Foreground = own ? (Brush)FindResource("OrangeBrush") : new SolidColorBrush(Color.FromRgb(0x8F, 0xB8, 0xE8))
            });
            if (l.Launcher) head.Inlines.Add(new Run(" ◆") { FontSize = 10, Foreground = muted, ToolTip = Loc.T("chat_from_launcher") });
            var time = l.At > 0 ? DateTimeOffset.FromUnixTimeSeconds(l.At).LocalDateTime : DateTime.MinValue;
            if (time != DateTime.MinValue)
                head.Inlines.Add(new Run("   " + Bidi.Mark() + (time.Date == DateTime.Today ? Dates.Time(time) : Dates.Stamp(time))) { Foreground = muted });
            if (!own && l.From != "")
            {
                var from0 = l.From;
                head.Cursor = Cursors.Hand;
                head.ToolTip = Loc.T("chat_name_tip");
                head.MouseLeftButtonUp += (_, e) => { e.Handled = true; ShowPlayerMenu(from0, head); };
            }
            box.Children.Add(head);
        }
        bool mention = IsMention(l);
        var bubble = new Border
        {
            CornerRadius = own ? new CornerRadius(6, 6, 2, 6) : new CornerRadius(6, 6, 6, 2),
            Background = own ? new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0x99, 0x00))
                : mention ? new SolidColorBrush(Color.FromArgb(0x2A, 0xFF, 0x99, 0x00)) : new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)),
            BorderBrush = own ? new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0x99, 0x00))
                : mention ? (Brush)FindResource("OrangeBrush") : new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(mention ? 2 : 1), Padding = new Thickness(11, 7, 11, 7),
            HorizontalAlignment = own ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = new TextBlock { Text = l.Text, TextWrapping = TextWrapping.Wrap, FontSize = 15 }
        };
        box.Children.Add(bubble);
        if (!own && l.Channel == "whisper" && ChallengeSeed(l.Text) is int chSeed)
        {
            var accept = new Button { Style = (Style)FindResource("PrimaryButton"), Padding = new Thickness(12, 6, 12, 6), FontSize = 13, Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
                Content = Loc.T("lg_ch_accept").ToUpper(UiCulture) };
            var from = l.From;
            accept.Click += async (_, _) => await AcceptChallengeAsync(from, chSeed);
            box.Children.Add(accept);
        }
        if (!own && l.From != "")
        {
            var menu = new ContextMenu();
            void Item(string key, Action act) { var mi = new MenuItem { Header = Loc.T(key) }; mi.Click += (_, _) => act(); menu.Items.Add(mi); }
            if (ProfileOn) Item("prf_view", () => _ = OpenProfileAsync(l.From));
            Item("fr_whisper", () => OpenChannel(l.From));
            if (_feat.Friends && !IsFriend(l.From)) Item("fr_add_this", async () => await FriendActionAsync("add", l.From));
            Item("chat_hide", () => SetHidden(l.From, true));
            Item("chat_report", () => ReportChatLine(l));
            bubble.ContextMenu = menu;
            bubble.ToolTip = Loc.T("chat_rightclick");
        }
        return box;
    }

    private void SetHidden(string name, bool hide)
    {
        _u.HiddenPlayers.RemoveAll(h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (hide) _u.HiddenPlayers.Add(name);
        SettingsService.Save(_u);
        if (hide && _channel.Equals(name, StringComparison.OrdinalIgnoreCase)) _channel = "";
        _unread.Remove(name);
        RenderAllSocial();
        FriendsStatus.Text = SpAddStatus.Text = Loc.T(hide ? "chat_hidden_done" : "chat_unhidden_done", name);
    }

    private void ReportChatLine(SocialClient.ChatLine l)
    {
        var when = l.At > 0 ? Dates.Stamp(DateTimeOffset.FromUnixTimeSeconds(l.At)) : "";
        var channel = l.Channel == "world" ? "World" : "Whisper";
        var preset = Loc.T("chat_report_preset", when, l.From, channel, l.Text, _social?.Server ?? "");
        OpenReport(preset);
    }

    private bool _chatSending;

    private async void ChatSend_Click(object sender, RoutedEventArgs e)
    {
        var input = (sender as FrameworkElement)?.Tag as string == "panel" ? SpChatInput : ChatInput;
        var hints = new[] { ChatHint, SpChatHint };
        var ctx = _social;
        var text = input.Text.Trim();
        if (ctx == null || ctx.Token == "" || text == "" || !_feat.Chat || _chatSending) return;
        _chatSending = true;   // zweimal Enter: nicht doppelt senden
        if (sender is Button sb) sb.IsEnabled = false;
        try
        {
            var r = await SocialClient.SayAsync(ctx.Ip, ctx.Folder, ctx.Token, _channel, text);
            if (r.Ok)
            {
                input.Clear();
                await PollChatAsync(ctx);
                RenderChat(scrollToEnd: true);
            }
            else foreach (var h in hints) { h.Text = r.Message; h.Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0xA0, 0x4D)); }
        }
        catch (Exception ex) { foreach (var h in hints) { h.Text = ex.Message; h.Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0xA0, 0x4D)); } }
        finally { _chatSending = false; if (sender is Button b2) b2.IsEnabled = true; input.Focus(); }
    }

    private void ChatInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; ChatSend_Click(sender, e); }
    }

    // ---------- Bausteine ----------
    private static TextBlock FrSection(string text) => new()
    {
        Text = text.ToUpperInvariant(), FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 12, 0, 6),
        Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0x00))
    };

    private static TextBlock FrMuted(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new Thickness(0, 2, 0, 8),
        Foreground = (Brush)Application.Current.FindResource("MutedBrush")
    };

    private static FrameworkElement FrRow(string name, string state, Brush dot, params UIElement[] buttons)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 8), LastChildFill = true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in buttons) actions.Children.Add(b);
        DockPanel.SetDock(actions, Dock.Right);
        dock.Children.Add(actions);
        var e = new Ellipse { Width = 9, Height = 9, Fill = dot, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(e, Dock.Left);
        dock.Children.Add(e);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.Bold, FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = state, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (Brush)Application.Current.FindResource("MutedBrush") });
        dock.Children.Add(text);
        return dock;
    }

    private Button FrIconButton(string glyph, string tip, Func<Task> act)
    {
        var b = new Button { Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(4, 0, 0, 0), ToolTip = tip, FontSize = 13 };
        b.Content = new TextBlock { Text = glyph, Style = (Style)FindResource("Icon"), FontSize = 12, Margin = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        b.Click += async (_, _) => { b.IsEnabled = false; try { await act(); } finally { b.IsEnabled = true; } };
        return b;
    }
}
