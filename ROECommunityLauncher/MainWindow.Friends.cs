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
/// Freunde und Chat (Server mit VERSION friends=1 chat=1). Konto und Server sind die auf der Spielen-Seite gewählten.
/// Offen: Chat alle 3 s, Freunde alle 10 s. Sonst alle 25 s, damit Flüsternachrichten den Launcher erreichen
/// (der Server zählt einen Launcher 30 s nach der letzten Anfrage als offen). Minimiert: keine Abfragen.
/// </summary>
public partial class MainWindow
{
    private sealed record SocialContext(string Key, string Ip, string Folder, string Token, string Name, string Server);

    private readonly DispatcherTimer _chatTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _socialTimer = new() { Interval = TimeSpan.FromSeconds(25) };
    private SocialContext? _social;
    private SocialClient.Features _feat = new(false, false);
    private SocialClient.FriendList? _friends;
    private readonly List<SocialClient.ChatLine> _chat = new();
    private readonly Dictionary<string, int> _unread = new(StringComparer.OrdinalIgnoreCase);
    private long _chatCursor;
    private bool _chatLoaded, _chatGap, _socialBusy, _chatBusy;
    private string _channel = "";   // "" = World, sonst der Name des Gesprächspartners
    private string _myName = "";
    private DateTime _friendsAt = DateTime.MinValue;
    private readonly Dictionary<string, string> _ipCache = new();

    private bool FriendsVisible => FriendsPage.Visibility == Visibility.Visible;

    private void InitFriends()
    {
        _chatTimer.Tick += async (_, _) => await PollSocialAsync(FriendsVisible);
        _socialTimer.Tick += async (_, _) => { if (!FriendsVisible) await PollSocialAsync(false); };
        _socialTimer.Start();
        StateChanged += async (_, _) => { if (WindowState != WindowState.Minimized) await PollSocialAsync(FriendsVisible); };
        Loc.Changed += () => { RenderFriends(); RenderChannels(); RenderChat(); };
        Loaded += async (_, _) => await PollSocialAsync(false, forceFriends: true);
    }

    private void OnFriendsPageShown(bool shown)
    {
        if (!IsInitialized) return;
        if (shown)
        {
            _chatTimer.Start();
            if (_channel != "") _unread.Remove(_channel);
            UpdateFriendsBadge();
            RenderFriends(); RenderChannels(); RenderChat();
            _ = PollSocialAsync(true, forceFriends: true);
        }
        else _chatTimer.Stop();
    }

    private void FriendsNav_Click(object sender, RoutedEventArgs e) => ShowPage("friends");

    /// <summary>Server oder Konto gewechselt: alles für den neuen Kontext neu laden.</summary>
    private void ResetSocial()
    {
        if (!IsInitialized) return;
        _social = null; _friends = null; _chat.Clear(); _unread.Clear();
        _chatCursor = 0; _chatLoaded = false; _chatGap = false; _channel = ""; _myName = "";
        _friendsAt = DateTime.MinValue;
        RenderFriends(); RenderChannels(); RenderChat(); UpdateFriendsBadge();
        _ = PollSocialAsync(FriendsVisible, forceFriends: true);
    }

    private async Task<SocialContext?> SocialContextAsync()
    {
        var sv = SelectedServer; var acc = SelectedAccount?.Account;
        if (sv == null) return null;
        var host = PlayService.ServerHost(sv.Address);
        if (!_ipCache.TryGetValue(host, out var ip))
        {
            var ips = await PlayService.ResolveIpsAsync(host);
            ip = ips[0];
            _ipCache[host] = ip;
        }
        var folder = RoePaths.AccountFolder(sv.Address);
        _feat = await SocialClient.FeaturesAsync(ip, folder);
        FriendsNav.Visibility = _feat.Friends || _feat.Chat ? Visibility.Visible : Visibility.Collapsed;
        if (!_feat.Friends && !_feat.Chat) return null;
        if (acc == null || acc.Token == "") return new SocialContext("", ip, folder, "", "", sv.Label);
        return new SocialContext(sv.Address + "|" + acc.Name, ip, folder, acc.Token, acc.Name, sv.Label);
    }

    /// <summary>Ein Abfrage-Takt. visible: die Seite ist offen (Chat jedes Mal, Freunde alle 10 s), sonst gedrosselt.</summary>
    private async Task PollSocialAsync(bool visible, bool forceFriends = false)
    {
        if (_socialBusy || WindowState == WindowState.Minimized) return;
        _socialBusy = true;
        try
        {
            var ctx = await SocialContextAsync();
            if (ctx?.Key != _social?.Key && _social != null)
            {
                _friends = null; _chat.Clear(); _unread.Clear(); _chatCursor = 0; _chatLoaded = false; _channel = "";
            }
            _social = ctx;
            if (ctx == null || ctx.Token == "")
            {
                if (ctx == null && FriendsVisible) ShowPage("play");   // dieser Server kann keine Freunde/Chat
                ShowSocialProblem(ctx == null ? "" : Loc.T("fr_need_account"));
                return;
            }
            FriendsAs.Text = Loc.T("fr_as", ctx.Name, ctx.Server);
            var friendsDue = forceFriends || DateTime.UtcNow - _friendsAt > TimeSpan.FromSeconds(visible ? 10 : 60);
            if (_feat.Friends && friendsDue)
            {
                _friends = await SocialClient.FriendsAsync(ctx.Ip, ctx.Folder, ctx.Token);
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
            ShowSocialProblem(ex is InvalidOperationException or TimeoutException ? ex.Message : Loc.T("fr_err_offline_server"));
        }
        finally { _socialBusy = false; }
    }

    private async Task PollChatAsync(SocialContext ctx)
    {
        if (_chatBusy) return;
        _chatBusy = true;
        try
        {
            bool first = !_chatLoaded, added = false;
            for (int i = 0; i < 5; i++)
            {
                var page = await SocialClient.ChatAsync(ctx.Ip, ctx.Folder, ctx.Token, _chatCursor);
                if (page.Name != "") _myName = page.Name;
                if (page.Gap && _chatLoaded) _chatGap = true;
                var known = new HashSet<long>(_chat.Select(l => l.Id));
                foreach (var l in page.Lines.Where(l => !known.Contains(l.Id)))
                {
                    _chat.Add(l);
                    added = true;
                    // Ungelesen: eingehende Flüsternachrichten, die man gerade nicht vor sich hat
                    if (!first && l.Channel == "whisper" && !l.Own && !IsHidden(l.From) && !(FriendsVisible && _channel.Equals(l.From, StringComparison.OrdinalIgnoreCase)))
                        _unread[l.From] = _unread.GetValueOrDefault(l.From) + 1;
                }
                _chatCursor = page.Cursor;
                _chatLoaded = true;
                if (!page.More) break;
            }
            if (_chat.Count > 600) _chat.RemoveRange(0, _chat.Count - 600);
            if (added || first) { RenderChannels(); RenderChat(); }
        }
        finally { _chatBusy = false; }
    }

    private void ShowSocialProblem(string text)
    {
        FriendsProblem.Text = text;
        FriendsProblem.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
        FriendsBody.IsEnabled = _social?.Token is { Length: > 0 };
        if (_social == null || _social.Token == "") FriendsAs.Text = Loc.T("fr_intro");
    }

    private void UpdateFriendsBadge()
    {
        var n = (_friends?.RequestsIn.Count ?? 0) + _unread.Values.Sum();
        FriendsBadge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        FriendsBadgeText.Text = n > 99 ? "99+" : n.ToString();
    }

    private bool IsHidden(string name) => _u.HiddenPlayers.Any(h => h.Equals(name, StringComparison.OrdinalIgnoreCase));

    private bool IsFriend(string name) => _friends?.Friends.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) == true;

    // ---------- Freundesliste ----------
    private void RenderFriends()
    {
        if (!IsInitialized) return;
        FriendsHost.Children.Clear();
        AddFriendButtonsEnabled(_feat.Friends);
        var list = _friends;
        if (!_feat.Friends) { FriendsHost.Children.Add(FrMuted(Loc.T("fr_no_friends_feature"))); return; }
        if (list == null) { FriendsHost.Children.Add(FrMuted(Loc.T("fr_loading"))); return; }

        if (list.RequestsIn.Count > 0)
        {
            FriendsHost.Children.Add(FrSection(Loc.T("fr_requests_in", list.RequestsIn.Count.ToString())));
            foreach (var n in list.RequestsIn)
                FriendsHost.Children.Add(FrRow(n, Loc.T("fr_wants"), Brushes.Orange,
                    FrIconButton("", Loc.T("fr_accept"), async () => await FriendActionAsync("accept", n)),
                    FrIconButton("", Loc.T("fr_decline"), async () => await FriendActionAsync("decline", n))));
        }

        FriendsHost.Children.Add(FrSection(Loc.T("fr_friends", list.Friends.Count.ToString(), list.Limit.ToString())));
        if (list.Friends.Count == 0) FriendsHost.Children.Add(FrMuted(Loc.T("fr_none")));
        foreach (var f in list.Friends.OrderBy(f => f.State == "offline" && !f.Launcher ? 1 : 0).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
        {
            var buttons = new List<UIElement>();
            if (_feat.Chat) buttons.Add(FrIconButton("", Loc.T("fr_whisper"), () => { OpenChannel(f.Name); return Task.CompletedTask; }));
            buttons.Add(FrIconButton("", Loc.T("fr_remove"), async () =>
            {
                if (Dlg.Show(this, Loc.T("fr_remove_confirm", f.Name), Loc.T("fr_title"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                    await FriendActionAsync("remove", f.Name);
            }));
            FriendsHost.Children.Add(FrRow(f.Name, FriendState(f), StateBrush(f), buttons.ToArray()));
        }

        if (list.RequestsOut.Count > 0)
        {
            FriendsHost.Children.Add(FrSection(Loc.T("fr_requests_out")));
            foreach (var n in list.RequestsOut) FriendsHost.Children.Add(FrRow(n, Loc.T("fr_waiting"), Brushes.Gray));
        }
        if (_u.HiddenPlayers.Count > 0)
        {
            FriendsHost.Children.Add(FrSection(Loc.T("fr_hidden")));
            foreach (var n in _u.HiddenPlayers.ToList())
                FriendsHost.Children.Add(FrRow(n, Loc.T("fr_hidden_note"), Brushes.Gray,
                    FrIconButton("", Loc.T("fr_unhide"), () => { SetHidden(n, false); return Task.CompletedTask; })));
        }
    }

    private void AddFriendButtonsEnabled(bool on) { FriendAddBox.IsEnabled = on; FriendAddButton.IsEnabled = on; }

    private static string FriendState(SocialClient.Friend f)
    {
        var s = f.State switch
        {
            "lobby" => Loc.T("fr_st_lobby"),
            "searching" => Loc.T("fr_st_searching"),
            "room" => f.Room != "" ? Loc.T("fr_st_room_named", f.Room) : Loc.T("fr_st_room"),
            "match" => string.Join(" · ", new[] { Loc.T(f.Custom ? "fr_st_match_custom" : "fr_st_match"), f.MapTitle, f.ModeTitle }.Where(x => x != "")),
            _ => Loc.T("fr_st_offline")
        };
        return f.State == "offline" && f.Launcher ? s + " · " + Loc.T("fr_st_launcher") : s;
    }

    private static Brush StateBrush(SocialClient.Friend f) => f.State switch
    {
        "lobby" => new SolidColorBrush(Color.FromRgb(0x7F, 0xD6, 0xA0)),
        "searching" => new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0x00)),
        "room" => new SolidColorBrush(Color.FromRgb(0x8F, 0xB8, 0xE8)),
        "match" => new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D)),
        _ => f.Launcher ? new SolidColorBrush(Color.FromRgb(0x8F, 0xB8, 0xE8)) : new SolidColorBrush(Color.FromRgb(0x5C, 0x6B, 0x7A))
    };

    private async Task FriendActionAsync(string action, string name)
    {
        var ctx = _social;
        if (ctx == null || ctx.Token == "") return;
        FriendsStatus.Text = "";
        try
        {
            var r = await SocialClient.FriendAsync(ctx.Ip, ctx.Folder, ctx.Token, action, name);
            if (r.Ok && r.List != null) { _friends = r.List; _friendsAt = DateTime.UtcNow; RenderFriends(); UpdateFriendsBadge(); }
            FriendsStatus.Text = r.Ok ? Loc.T("fr_done_" + action, name) : r.Message;
            if (r.Ok) AddLog(Loc.T("fr_done_" + action, name));
        }
        catch (Exception ex) { FriendsStatus.Text = ex.Message; }
    }

    private async void FriendAdd_Click(object sender, RoutedEventArgs e)
    {
        var name = FriendAddBox.Text.Trim();
        if (name == "") return;
        if (_myName != "" && name.Equals(_myName, StringComparison.OrdinalIgnoreCase)) { FriendsStatus.Text = Loc.T("fr_err_you"); return; }
        FriendAddButton.IsEnabled = false;
        try { await FriendActionAsync("add", name); FriendAddBox.Clear(); }
        finally { FriendAddButton.IsEnabled = _feat.Friends; }
    }

    private void FriendAddBox_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) FriendAdd_Click(sender, e); }

    // ---------- Chat ----------
    private void OpenChannel(string name)
    {
        _channel = name;
        _unread.Remove(name);
        UpdateFriendsBadge();
        RenderChannels();
        RenderChat(scrollToEnd: true);
        ChatInput.Focus();
    }

    private void RenderChannels()
    {
        if (!IsInitialized) return;
        ChannelHost.Children.Clear();
        if (!_feat.Chat) return;
        var partners = _chat.Where(l => l.Channel == "whisper").Select(l => l.Own ? l.To : l.From)
            .Where(n => n != "" && !IsHidden(n)).Reverse().Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
        if (_channel != "" && !partners.Contains(_channel, StringComparer.OrdinalIgnoreCase)) partners.Insert(0, _channel);
        ChannelHost.Children.Add(FrChip(Loc.T("chat_world"), "", _channel == ""));
        foreach (var p in partners)
        {
            var n = _unread.GetValueOrDefault(p);
            ChannelHost.Children.Add(FrChip(n > 0 ? $"{p} ({n})" : p, p, _channel.Equals(p, StringComparison.OrdinalIgnoreCase)));
        }
        ChatHint.Text = _channel == "" ? Loc.T("chat_hint_world") : Loc.T("chat_hint_whisper", _channel);
        ChatHint.Foreground = new SolidColorBrush(Color.FromRgb(0x71, 0x83, 0x96));
    }

    private RadioButton FrChip(string text, string channel, bool on)
    {
        var b = new RadioButton { Content = text, GroupName = "chatch", IsChecked = on, Style = (Style)FindResource("LangChip"), Margin = new Thickness(0, 0, 8, 6) };
        b.Click += (_, _) => OpenChannel(channel);
        return b;
    }

    private void RenderChat(bool scrollToEnd = false)
    {
        if (!IsInitialized) return;
        bool atEnd = scrollToEnd || ChatScroll.VerticalOffset >= ChatScroll.ScrollableHeight - 4;
        ChatHost.Children.Clear();
        if (!_feat.Chat) { ChatHost.Children.Add(FrMuted(Loc.T("chat_no_feature"))); return; }
        if (_chatGap) ChatHost.Children.Add(FrMuted(Loc.T("chat_gap")));
        var lines = _chat.Where(l => _channel == ""
                ? l.Channel == "world"
                : l.Channel == "whisper" && (l.From.Equals(_channel, StringComparison.OrdinalIgnoreCase) || l.To.Equals(_channel, StringComparison.OrdinalIgnoreCase)))
            .Where(l => l.Own || !IsHidden(l.From)).ToList();
        if (lines.Count == 0) ChatHost.Children.Add(FrMuted(_chatLoaded ? Loc.T("chat_empty") : Loc.T("fr_loading")));
        foreach (var l in lines) ChatHost.Children.Add(ChatRow(l));
        if (atEnd) _ = Dispatcher.InvokeAsync(() => ChatScroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    private FrameworkElement ChatRow(SocialClient.ChatLine l)
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6), FontSize = 13 };
        var time = l.At > 0 ? DateTimeOffset.FromUnixTimeSeconds(l.At).LocalDateTime.ToString("t") : "";
        tb.Inlines.Add(new Run(time + "  ") { Foreground = new SolidColorBrush(Color.FromRgb(0x71, 0x83, 0x96)), FontSize = 11 });
        var who = l.Channel == "whisper" && l.Own ? "→ " + l.To : l.From;
        tb.Inlines.Add(new Run(who) { FontWeight = FontWeights.Bold, Foreground = l.Own ? (Brush)FindResource("OrangeBrush") : new SolidColorBrush(Color.FromRgb(0x8F, 0xB8, 0xE8)) });
        if (l.Launcher) tb.Inlines.Add(new Run(" ◆") { FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(0x71, 0x83, 0x96)), ToolTip = Loc.T("chat_from_launcher") });
        tb.Inlines.Add(new Run(": " + l.Text));
        if (!l.Own && l.From != "")
        {
            var menu = new ContextMenu();
            void Item(string key, Action act) { var mi = new MenuItem { Header = Loc.T(key) }; mi.Click += (_, _) => act(); menu.Items.Add(mi); }
            Item("fr_whisper", () => OpenChannel(l.From));
            if (_feat.Friends && !IsFriend(l.From)) Item("fr_add_this", async () => await FriendActionAsync("add", l.From));
            Item("chat_hide", () => SetHidden(l.From, true));
            Item("chat_report", () => ReportChatLine(l));
            tb.ContextMenu = menu;
            tb.ToolTip = Loc.T("chat_rightclick");
        }
        return tb;
    }

    private void SetHidden(string name, bool hide)
    {
        _u.HiddenPlayers.RemoveAll(h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (hide) _u.HiddenPlayers.Add(name);
        SettingsService.Save(_u);
        if (hide && _channel.Equals(name, StringComparison.OrdinalIgnoreCase)) _channel = "";
        _unread.Remove(name);
        UpdateFriendsBadge();
        RenderFriends(); RenderChannels(); RenderChat();
        FriendsStatus.Text = Loc.T(hide ? "chat_hidden_done" : "chat_unhidden_done", name);
    }

    private void ReportChatLine(SocialClient.ChatLine l)
    {
        var when = l.At > 0 ? DateTimeOffset.FromUnixTimeSeconds(l.At).LocalDateTime.ToString("g") : "";
        var channel = l.Channel == "world" ? "World" : "Whisper";
        var preset = Loc.T("chat_report_preset", when, l.From, channel, l.Text, _social?.Server ?? "");
        var server = SelectedServer?.Address ?? "";
        var system = ReportService.SystemInfo(server, Dx12Box.IsChecked == true, VoiceBox.IsChecked == true, _s.Firewall);
        new ReportWindow(this, _cfg.SupportUrl, server, system, preset).ShowDialog();
    }

    private async void ChatSend_Click(object sender, RoutedEventArgs e)
    {
        var ctx = _social;
        var text = ChatInput.Text.Trim();
        if (ctx == null || ctx.Token == "" || text == "" || !_feat.Chat) return;
        ChatSendButton.IsEnabled = false;
        try
        {
            var r = await SocialClient.SayAsync(ctx.Ip, ctx.Folder, ctx.Token, _channel, text);
            if (r.Ok)
            {
                ChatInput.Clear();
                await PollChatAsync(ctx);
                RenderChat(scrollToEnd: true);
            }
            else { ChatHint.Text = r.Message; ChatHint.Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0xA0, 0x4D)); }
        }
        catch (Exception ex) { ChatHint.Text = ex.Message; ChatHint.Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0xA0, 0x4D)); }
        finally { ChatSendButton.IsEnabled = true; ChatInput.Focus(); }
    }

    private void ChatInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; ChatSend_Click(sender, e); }
    }

    // ---------- Bausteine ----------
    private static TextBlock FrSection(string text) => new()
    {
        Text = text.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 12, 0, 6),
        Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x99, 0x00))
    };

    private static TextBlock FrMuted(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 2, 0, 8),
        Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x9B, 0xAB))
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
        text.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.Bold, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = state, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0x9B, 0xAB)) });
        dock.Children.Add(text);
        return dock;
    }

    private Button FrIconButton(string glyph, string tip, Func<Task> act)
    {
        var b = new Button { Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(4, 0, 0, 0), ToolTip = tip, FontSize = 11 };
        b.Content = new TextBlock { Text = glyph, Style = (Style)FindResource("Icon"), FontSize = 11 };
        AutomationPropertiesHelper(b, tip);
        b.Click += async (_, _) => { b.IsEnabled = false; try { await act(); } finally { b.IsEnabled = true; } };
        return b;
    }

    private static void AutomationPropertiesHelper(Button b, string name) =>
        System.Windows.Automation.AutomationProperties.SetName(b, name);
}
