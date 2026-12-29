using System.Windows;
using System.Windows.Controls;
using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Hinweise unten rechts (Freunde, Anfragen, Erwähnungen), Infobereich neben der Uhr, Autostart und Discord-Status.
/// </summary>
public partial class MainWindow
{
    private TrayIcon? _tray;
    private DiscordPresence? _discord;
    private readonly DateTimeOffset _launcherStart = DateTimeOffset.UtcNow;
    private DateTimeOffset? _gameStart;
    private readonly System.Windows.Threading.DispatcherTimer _presenceTimer = new() { Interval = TimeSpan.FromSeconds(60) };

    /// <summary>Fenster nicht zu sehen (minimiert oder im Infobereich).</summary>
    private bool Away => WindowState == WindowState.Minimized || !IsVisible;

    /// <summary>Ausdrücklich beenden (Menü „Beenden“, Update, Steam-Übergabe): dann nicht in den Infobereich ausblenden.</summary>
    private bool _exiting, _closed;

    private bool NotifyAny => _u.NotifyOnline || _u.NotifyGame || _u.NotifyMatch || _u.NotifyRequest || _u.NotifyMention;

    private void InitNotify()
    {
        UpdateTray();
        InitRenderGuard();
        Autostart.Repair();
        if (DiscordPresence.ValidId(_cfg.DiscordAppId)) _discord = new DiscordPresence(_cfg.DiscordAppId);
        _presenceTimer.Tick += async (_, _) => { if (_discord != null && _u.DiscordStatus) await _discord.RetryAsync(); };
        _presenceTimer.Start();
        OnReady(() => _ = UpdatePresenceAsync());
        Closed += (_, _) =>
        {
            _closed = true;
            foreach (var t in new[] { _presenceTimer, _statsTimer, _newsTimer, _streamTimer, _awayTimer, _eventTimer, _steamTimer, _chatTimer, _socialTimer,
                                      _liveTimer, _lgTimer, _solWhoTimer, _mailTimer, _ticketTimer, _tourTimer, _tourTick })
                t.Stop();
            _tray?.Dispose();
            _discord?.Dispose(); _discord = null;
            Toast.CloseAll();
            Application.Current.Shutdown();
        };
        // Aus dem Infobereich zurück: gleich aktualisieren
        IsVisibleChanged += async (_, _) =>
        {
            if (!IsVisible) return;
            await PollSocialAsync(FriendsVisible);
            await StatsTickAsync();
            await RefreshStreamsAsync();
        };
    }

    // ---------- Infobereich ----------
    private void UpdateTray()
    {
        if (_u.TrayOnClose && _tray == null && !UiTestMode.Active)
            _tray = new TrayIcon("RoE Community Launcher", () => Dispatcher.BeginInvoke(BringToFront), TrayMenu);
        else if (!_u.TrayOnClose && _tray != null) { _tray.Dispose(); _tray = null; if (!IsVisible) BringToFront(); }
    }

    private TrayFlyout? _trayFlyout;

    /// <summary>Rechtsklick auf das Symbol im Infobereich: Menü mit Profil, Serverstand und den wichtigsten Aktionen.</summary>
    private void TrayMenu() => Dispatcher.BeginInvoke(() =>
    {
        if (_trayFlyout != null) { _trayFlyout.Close(); _trayFlyout = null; }
        var name = _social?.Name is { Length: > 0 } sn ? sn : (AccountBox.SelectedItem as AccountItem)?.Account?.Name ?? "";
        var server = SelectedServer?.Name ?? "";
        int friendsOnline = _friends?.Friends.Count(f => f.Online) ?? 0, friendsAll = _friends?.Friends.Count ?? 0;
        var status = _gameRunning ? Loc.T("trf_status_game", server)
            : name == "" ? Loc.T("trf_status_none") : Loc.T("trf_status_online", server);
        System.Windows.Media.ImageSource? avatar = null;
        try { if (name != "" && _avatars != null && AvServer != "") avatar = _avatars.For(AvServer, name); } catch { }
        var profile = new TrayProfile(name, server, status, avatar,
            TotalOnline.Text is { Length: > 0 } o && o != "–" ? o : null,
            TotalMatches.Text is { Length: > 0 } m && m != "–" ? m : null,
            _friends != null ? $"{friendsOnline}/{friendsAll}" : null);

        void Front() { BringToFront(); }
        var actions = new List<TrayAction?>
        {
            new TrayAction("\uf04b", _gameRunning ? Loc.T("play_running") : Loc.T("trf_play"), () => { Front(); ShowPage("play"); Play_Click(this, new RoutedEventArgs()); },
                !_gameRunning && PlayButton.IsEnabled),
            SteamPlayButton.Visibility == Visibility.Visible
                ? new TrayAction("\uf1b6", Loc.T("trf_steam_play"), () => { Front(); ShowPage("play"); SteamPlay_Click(this, new RoutedEventArgs()); },
                    !_gameRunning && PlayButton.IsEnabled && SteamPlayButton.IsEnabled, Brand: true)
                : null,
            new TrayAction("\uf0c0", Loc.T("trf_open_friends"), () => { Front(); SetPanel(true); }, _social != null,
                _unread.Values.Sum() + _worldUnread is > 0 and var unread ? Loc.T("trf_unread", unread) : null),
            LiveNav.Visibility == Visibility.Visible ? new TrayAction("\uf05b", Loc.T("trf_matches_open"), () => { Front(); LiveNav_Click(this, new RoutedEventArgs()); }) : null,
            LeaderboardNav.Visibility == Visibility.Visible ? new TrayAction("\uf091", Loc.T("trf_leaderboard"), () => { Front(); LeaderboardNav_Click(this, new RoutedEventArgs()); }) : null,
            ProfileOn ? new TrayAction("\uf2bb", Loc.T("trf_profile"), () => { Front(); _ = OpenProfileAsync(MyName); }) : null,
            ProfileOn ? new TrayAction("\uf0e0", Loc.T("trf_mail"), () => { Front(); _ = OpenMailAsync(null); }, true, _mailUnread > 0 ? Loc.T("trf_mail_new", _mailUnread) : null) : null,
            new TrayAction("\uf522", Loc.T("trf_solitaire"), () => { Front(); _lgView = "solitaire"; ShowPage("lounge"); }, true, DailySolvedToday() ? null : Loc.T("trf_sol_daily")),
            null,
            new TrayAction("\uf188", Loc.T("trf_report"), () => { Front(); OpenReport(""); }),
            new TrayAction("\uf013", Loc.T("trf_settings"), () => { Front(); ShowPage("settings"); }),
            new TrayAction("\uf019", Loc.T("trf_updates"), async () => { Front(); ShowSettingsTab("updates"); await CheckUpdatesAsync(true); }),
            null,
            new TrayAction("\uf011", Loc.T("tray_exit"), ExitLauncher)
        };
        // aufeinanderfolgende oder führende Trennlinien entfernen (wenn Einträge fehlen)
        var clean = new List<TrayAction?>();
        foreach (var a in actions)
            if (a != null || (clean.Count > 0 && clean[^1] != null)) clean.Add(a);
        _trayFlyout = new TrayFlyout(profile, clean);
        _trayFlyout.Closed += (_, _) => _trayFlyout = null;
        _trayFlyout.Show();
    });

    /// <summary>X in der Titelleiste: in den Infobereich (falls eingeschaltet), sonst beenden.</summary>
    private void CloseOrHide()
    {
        if (_tray == null) { Close(); return; }   // läuft ein Spiel, bleibt der Launcher im Infobereich und räumt danach auf
        Hide();
        if (!_u.TrayHintShown)
        {
            _u.TrayHintShown = true;
            SettingsService.Save(_u);
            Toast.Show("RoE Community Launcher", Loc.T("tray_hint"), "R", BringToFront);
        }
    }

    private void ExitLauncher()
    {
        BringToFront();   // falls eine Rückfrage kommt (Spiel läuft), muss das Fenster zu sehen sein
        _exiting = true;
        Close();
    }

    // ---------- Hinweise ----------
    /// <summary>Nach jedem Abruf der Freundesliste: Änderungen gegenüber vorher als Hinweis zeigen.</summary>
    private void NotifyFriendChanges(SocialClient.FriendList? before, SocialClient.FriendList? now)
    {
        if (before == null || now == null || !NotifyAny) return;
        if (_gameRunning && !_u.NotifyWhilePlaying) return;
        var old = before.Friends.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        int shown = 0;
        foreach (var f in now.Friends)
        {
            if (shown >= 3 || IsHidden(f.Name) || !old.TryGetValue(f.Name, out var p)) continue;
            string? text = null;
            if (p.State == "offline" && f.State != "offline") { if (_u.NotifyGame) text = Loc.T("nt_game"); }
            else if (p.State == "offline" && !p.Launcher && f.Launcher) { if (_u.NotifyOnline) text = Loc.T("nt_online"); }
            else if (p.State != "match" && f.State == "match" && _u.NotifyMatch)
                text = f.ModeTitle != "" ? Loc.T("nt_match_mode", f.ModeTitle) : Loc.T("nt_match");
            if (text == null) continue;
            var name = f.Name;
            Toast.Show(name, text, Initial(name), () => { BringToFront(); OpenChannel(name); }, _avatars.For(AvServer, name), Toast.Green);
            shown++;
        }
        if (_u.NotifyRequest)
            foreach (var r in now.RequestsIn.Where(r => !before.RequestsIn.Contains(r, StringComparer.OrdinalIgnoreCase) && !IsHidden(r)).Take(2))
                Toast.Show(r, Loc.T("nt_request"), Initial(r), () => { BringToFront(); SetPanel(true); ShowSpTab("add"); }, _avatars.For(AvServer, r));
    }

    /// <summary>Jemand nennt den eigenen Namen im World-Chat.</summary>
    private bool IsMention(SocialClient.ChatLine l)
    {
        var me = _myName != "" ? _myName : _social?.Name ?? "";
        if (l.Own || l.Channel != "world" || me.Length < 3) return false;
        return System.Text.RegularExpressions.Regex.IsMatch(l.Text, @"(?<![\p{L}\p{N}_])@?" + System.Text.RegularExpressions.Regex.Escape(me) + @"(?![\p{L}\p{N}_])",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    private void NotifyMention(SocialClient.ChatLine l)
    {
        if (!_u.NotifyMention || (_gameRunning && !_u.NotifyWhilePlaying)) return;
        if (IsActive && ChatOnScreen && _channel == "") return;   // man sieht es gerade
        var text = l.Text.Length > 90 ? l.Text[..90] + "…" : l.Text;
        Toast.Show(Loc.T("nt_mention", l.From), text, Initial(l.From), () => { BringToFront(); OpenChannel(""); }, _avatars.For(AvServer, l.From));
        if (_u.ChatFlash) TaskbarFlash.Start(this);
    }

    private static string Initial(string name) => name.Length > 0 ? char.ToUpperInvariant(name[0]).ToString() : "?";

    // ---------- Discord-Status ----------
    private async Task UpdatePresenceAsync()
    {
        if (_discord == null) return;
        if (!_u.DiscordStatus) { await _discord.SetAsync(null, null, null, Array.Empty<(string, string)>()); return; }
        var server = SelectedServer?.Label ?? "";
        var buttons = new List<(string, string)>();
        if (DiscordValid) buttons.Add(("Join the community", _cfg.DiscordUrl));
        if (_cfg.SourceUrl.StartsWith("https://github.com/")) buttons.Add(("Get the launcher", _cfg.SourceUrl.TrimEnd('/') + "/releases/latest"));
        if (_gameRunning)
        {
            _gameStart ??= DateTimeOffset.UtcNow;
            await _discord.SetAsync("In game", server != "" ? "Server: " + server : null, _gameStart, buttons);
        }
        else
        {
            _gameStart = null;
            await _discord.SetAsync("In the launcher", server != "" ? "Server: " + server : null, _launcherStart, buttons);
        }
    }

    // ---------- Einstellungen ----------
    private void LoadNotifySettings()
    {
        NtOnlineBox.IsChecked = _u.NotifyOnline;
        NtGameBox.IsChecked = _u.NotifyGame;
        NtMatchBox.IsChecked = _u.NotifyMatch;
        NtRequestBox.IsChecked = _u.NotifyRequest;
        NtMentionBox.IsChecked = _u.NotifyMention;
        NtPlayingBox.IsChecked = _u.NotifyWhilePlaying;
        TrayBox.IsChecked = _u.TrayOnClose;
        MinimizePlayBox.IsChecked = _u.MinimizeOnPlay;
        AutostartBox.IsChecked = Autostart.Enabled;
        AutostartOpenBox.IsChecked = _u.AutostartOpen;
        AutostartOpenBox.IsEnabled = Autostart.Enabled;
        DiscordBox.IsChecked = _u.DiscordStatus;
        DiscordBox.IsEnabled = _discord != null;
        DiscordHint.Text = Loc.T(_discord != null ? "set_discord_d" : "set_discord_off");
        AnimBackgroundBox.IsChecked = _u.AnimBackground;
    }

    private void NotifyOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        _u.NotifyOnline = NtOnlineBox.IsChecked == true;
        _u.NotifyGame = NtGameBox.IsChecked == true;
        _u.NotifyMatch = NtMatchBox.IsChecked == true;
        _u.NotifyRequest = NtRequestBox.IsChecked == true;
        _u.NotifyMention = NtMentionBox.IsChecked == true;
        _u.NotifyWhilePlaying = NtPlayingBox.IsChecked == true;
        SettingsService.Save(_u);
    }

    private void AppOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        _u.TrayOnClose = TrayBox.IsChecked == true;
        _u.MinimizeOnPlay = MinimizePlayBox.IsChecked == true;
        var auto = AutostartBox.IsChecked == true;
        if (auto != Autostart.Enabled) Autostart.Set(auto);
        AutostartOpenBox.IsEnabled = auto;
        _u.AutostartOpen = AutostartOpenBox.IsChecked == true;
        var discord = DiscordBox.IsChecked == true;
        var discordChanged = discord != _u.DiscordStatus;
        _u.DiscordStatus = discord;
        _u.AnimBackground = AnimBackgroundBox.IsChecked == true;
        SettingsService.Save(_u);
        UpdateScene();
        UpdateTray();
        if (discordChanged) _ = UpdatePresenceAsync();
    }

    private void NotifyTest_Click(object sender, RoutedEventArgs e)
    {
        var me = _myName != "" ? _myName : _social?.Name ?? "";
        if (me != "") Toast.Show(me, Loc.T("nt_online"), Initial(me), null, _avatars.For(AvServer, me), Toast.Green);
        else Toast.Show("RoE Community Launcher", Loc.T("nt_test"), "R");
    }
}
