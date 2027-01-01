using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using ROECommunityLauncher.Models;
using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>Ein Modus-Chip: Bezeichnung, Anzahl, optional Wartezeit.</summary>
public sealed record ModeChip(string Mode, string Count, string Extra, Visibility ExtraVisibility);

/// <summary>Anzeige einer Region im Serverstatus.</summary>
public sealed record RegionVm(string Title, string State, Brush Accent, double Dim, string Online, string OnlineLabel,
    string Queue, string QueueLabel, string Matches, string MatchesLabel,
    List<ModeChip> Modes, Visibility ModesVisibility)
{
    /// <summary>Kürzel (eu, as, na) zum Zuordnen der Live-Daten.</summary>
    public string Key { get; init; } = "";
    public string CustomBadge { get; init; } = "";
    public Visibility CustomBadgeVisibility { get; init; } = Visibility.Collapsed;
    public string Chevron { get; init; } = "";
    public Visibility ChevronVisibility { get; init; } = Visibility.Collapsed;
    public Visibility DetailVisibility { get; init; } = Visibility.Collapsed;
    public List<RegionGroup> Groups { get; init; } = new();
    public List<RegionSummary> Summaries { get; init; } = new();
    public Visibility TopSearchVisibility { get; init; } = Visibility.Collapsed;
    /// <summary>Zustandstext und farbige Linie nur, wenn die Region nicht im Normalzustand ist.</summary>
    public Visibility StateVisibility { get; init; } = Visibility.Collapsed;
    /// <summary>Die Modus-Chips wiederholen die Zeilen: aufgeklappt ausgeblendet.</summary>
    public Visibility ChipsVisibility => ModesVisibility;
    public string DetailEmpty { get; init; } = "";
    public Visibility DetailEmptyVisibility { get; init; } = Visibility.Collapsed;
    public string ShowAll { get; init; } = "";
}

/// <summary>Eine Gruppe in der aufgeklappten Region (Mitspielen, Laufend).</summary>
public sealed record RegionGroup(string Caption, List<RegionEntry> Rows);

/// <summary>Sammelzeile (Custom-Spiele, Training); öffnet die Matches-Seite mit diesem Reiter.</summary>
public sealed record RegionSummary(string Key, string Tab, string Icon, string Title, string Info, string Arrow);

/// <summary>Eine Zeile in der aufgeklappten Region: laufendes Match, Raum oder Suche.</summary>
public sealed record RegionEntry(string Icon, string Title, string Sub, string Right, Brush RightBrush, Visibility SubVisibility);

/// <summary>Anzeige eines News-Eintrags (Kachel und Artikel).</summary>
public sealed record NewsVm(string Title, string Body, Visibility BodyVisibility, string TypeLabel, Brush Accent, string DateLabel,
    Visibility PinnedVisibility, string PinnedLabel, string MoreLabel, string Link, Visibility LinkVisibility,
    ImageSource? Cover, Visibility CoverVisibility, string Id, string ShortDate, string Excerpt, string ReadLabel);

public partial class MainWindow : Window
{
    private sealed record AccountItem(RoeAccount? Account, string Label);

    public const string CreatorUrl = "https://www.void-creation.de";
    public const string TechUrl = "https://github.com/mschnati";

    private UserSettings _u = new();
    private RoeSettings _s = new();
    private readonly LauncherConfig _cfg = SettingsService.LoadConfig();
    private SteamInstall? _steam;
    private string _gameBase = "";
    private bool _busy, _updating;
    private int _serverToken, _roleToken;
    private string? _serverIp, _serverAddress;
    private UpdateInfo? _update;
    private bool _installing;
    // Wie im Skript von Barrufet alle 15 s (der Server-Cache im Launcher hält Antworten 10 s)
    private readonly DispatcherTimer _statsTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly DispatcherTimer _newsTimer = new() { Interval = TimeSpan.FromMinutes(15) };
    private List<NewsEntry> _news = new();
    private NewsSource _newsSource = NewsSource.Local;
    private DateTime _newsStamp = DateTime.Now;
    private readonly Dictionary<string, ImageSource?> _newsImages = new();
    private bool _imagesLoading;
    private string? _newsTopId;

    private static readonly Brush OkBrush = Frozen(0xA8, 0xE6, 0xB5);
    private static readonly Brush BadBrush = Frozen(0xE0, 0x7F, 0x7F);
    private static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    public MainWindow()
    {
        InitializeComponent();
        _u = SettingsService.Load();
        ReportService.CommunityOff = !_u.CommunityOnline;
        _s = RoeSettings.Load();
        if (string.IsNullOrEmpty(_s.Client) && RoePaths.IsClient(_u.GameFolder)) { _s.Client = _u.GameFolder; _s.Save(); }
        SourceInitialized += (_, _) =>
        {
            ApplyWindowFrame();
            FirewallService.OwnerWindow = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        };
        Loc.Changed += OnLanguageChanged;
        Closed += (_, _) => { Loc.Changed -= OnLanguageChanged; SaveLounge(); };
        Closing += (_, e) =>
        {
            // Alt+F4 und Taskleiste: bei „im Infobereich weiterlaufen“ nur ausblenden, beenden nur ausdrücklich (Menü „Beenden“)
            if (!_exiting && _tray != null) { e.Cancel = true; CloseOrHide(); return; }
            // Während eines Spiels nur nach Rückfrage schließen (die Sprachchat-DLL wäre sonst bis zum nächsten Start getauscht)
            if (_busy && Dlg.Show(this, Loc.T("dlg_close_running"), "RoE Community Launcher", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            { e.Cancel = true; _exiting = false; }
        };
        Application.Current.SessionEnding += (_, _) => _exiting = true;
        InitScene();
        ShowPage("play");
        RefreshAll();
        InitEventsAndSteam();
        InitStreams();
        InitLive();
        InitLeaderboard();
        InitRoadmap();
        InitSolitaireOnline();
        InitAway();
        InitTournaments();
        InitCards();
        InitFriends(); InitTickets(); InitNotify(); InitProfile(); InitNames();
        if (UiTestMode.Active)
        {
            // Testmodus: feste Fenstergröße (setzt der Testlauf), danach alle Seiten durchgehen
            OnReady(() => _ = new UiTestRunner(this, new UiTestHost(
                ShowPage, OpenProfileAsync, () => OpenMailAsync(null), ShowSettingsTab,
                tab => { if (tab == null) SetPanel(false); else { SetPanel(true); ShowSpTab(tab); } },
                () => MyName,
                async page => { if (page == "leaderboard") await LoadLeaderboardAsync(_lbRows.Count == 0); else if (page == "roadmap") await LoadRoadmapAsync();
                    else if (page == "region") { if (RegionList.ItemsSource is IEnumerable<RegionVm> rv && rv.FirstOrDefault() is { } first) _openRegions.Add(first.Key); RefreshRegionRows(); }
                    else if (page == "mytickets") { await CheckTicketsAsync(true); ShowMyTickets(); }
                    else if (page == "overlay-close") CloseProfileEditor();
                    else if (page.StartsWith("live-")) { _liveTab = page[5..]; RenderLive(); } },
                () => new ReportWindow(this, _cfg.SupportUrl, SelectedServer?.Address ?? "",
                    ReportService.SystemInfo(SelectedServer?.Address ?? "", Dx12Box.IsChecked == true, VoiceBox.IsChecked == true, _s.Firewall), "", TicketAccount, _ticketList.Count),
                () => new SetupWindow(_u, _cfg) { Owner = this },
                async () => { TrayMenu(); await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); return _trayFlyout; })).RunAsync());
        }
        else FitToScreen();
        OnReady(async () =>
        {
            try
            {
                await VoiceService.RestoreAllAsync(AddLog); // Original-DLL zurück, falls ein Absturz sie liegen ließ
                await ChatMarker.RemoveAllAsync();           // ebenso die Chat-Datei im Spielordner
                try { _steam = await Task.Run(() => SteamLocator.FindInstalls(_cfg.SteamAppId).FirstOrDefault()); }
                catch (Exception ex) { Services.Log.Write("steam: " + ex.Message); }
                RefreshAll();
                _statsTimer.Tick += async (_, _) => await StatsTickAsync();
                _statsTimer.Start();
                _newsTimer.Tick += async (_, _) =>
                {
                    await LoadNewsAsync();
                    // Updates auch während der Launcher offen ist erkennen (ohne erneute Rückfrage, nur Hinweis)
                    if (_u.CheckUpdates && !_installing && UpdateService.Configured(_cfg.UpdateRepo))
                        try { _update = await UpdateService.CheckAsync(_cfg.UpdateRepo); ShowUpdate(); }
                        catch (Exception ex) { Services.Log.Write("update check: " + ex.Message); }
                };
                _newsTimer.Start();
                if (!_u.SetupDone && !HasGame) WhenShown(OpenSetup);   // beim Start mit Windows erst, wenn das Fenster zu sehen ist
                await LoadNewsAsync();
                if (Environment.GetCommandLineArgs().Contains(UpdateInstaller.UpdatedArg))
                {
                    AddLog(Loc.T("upd_done", UpdateService.Current.ToString(3)));
                    Dlg.Show(this, Loc.T("upd_done", UpdateService.Current.ToString(3)), Loc.T("upd_done_title"), MessageBoxButton.OK, MessageBoxImage.Information);
                }
                if (!UiTestMode.Active) _ = Task.Run(() => UpdateInstaller.Cleanup());
                if (_u.CheckUpdates)
                {
                    if (IsVisible) await CheckUpdatesAsync(false);
                    else WhenShown(async () => await CheckUpdatesAsync(false));
                }
            }
            finally { SteamReady(); }   // auch nach einem Fehler: Sonst wartet der Steam-Helfer ewig
        });
    }

    // ---------- Fensterrahmen ----------
    /// <summary>Windows 11 zeichnet sonst einen Rahmen in der Akzentfarbe (oft gelb), der nicht zum Launcher passt.</summary>
    private void ApplyWindowFrame()
    {
        if (WindowFrame.Apply(this)) FrameBorder.BorderThickness = new Thickness(0);
    }

    private bool HasGame => GameFiles.ChooseFolder(_gameBase, Dx12Box.IsChecked == true, out _) != null;
    private RoeServer? SelectedServer => ServerBox.SelectedItem as RoeServer;
    private AccountItem? SelectedAccount => AccountBox.SelectedItem as AccountItem;

    // ---------- Navigation ----------
    private void ShowPage(string page)
    {
        // „chat“ ist die Freunde-Seite mit dem Chat im Blick (eigener Menüpunkt mit Zähler)
        var nav = page;
        if (page == "chat") page = "friends";
        if (!_navBack && page != _page) PushPageHistory();
        _page = page;
        foreach (var (name, el) in new (string, UIElement)[] { ("play", PlayPage), ("news", NewsPage), ("streams", StreamsPage), ("live", LivePage), ("leaderboard", LeaderboardPage), ("tournaments", TournamentsPage), ("roadmap", RoadmapPage), ("lounge", LoungePage), ("friends", FriendsPage), ("settings", SettingsPage), ("trans", TransPage), ("profile", ProfilePage), ("mail", MailPage) })
        {
            var show = name == page;
            if (show && el.Visibility != Visibility.Visible) FadeIn(el);
            el.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }
        if (page != "profile") CloseProfileEditor();
        PlayNav.IsChecked = page == "play";
        NewsNav.IsChecked = page == "news";
        StreamsNav.IsChecked = page == "streams";
        FriendsNav.IsChecked = page == "friends";
        LeaderboardNav.IsChecked = page == "leaderboard";
        LiveNav.IsChecked = page == "live";
        TournamentsNav.IsChecked = page == "tournaments";
        if (page == "tournaments") _ = LoadTournamentsPageAsync();
        OnLivePageShown(page == "live");
        if (page == "play") { RefreshLiveSoon(); _ = RefreshCardsAsync(); }
        RoadmapTop.Tag = page == "roadmap" ? "on" : null;
        LoungeNav.IsChecked = page == "lounge";
        OnLoungeShown(page == "lounge");
        SettingsTop.Tag = page == "settings" ? "on" : null;
        TransTop.Tag = page == "trans" ? "on" : null;
        SetupNav.IsChecked = false;
        if (page == "settings") LoadSettingsPage();
        OnFriendsPageShown(page == "friends");
        if (page == "trans") BuildTransparencyPage();
        if (nav == "chat") Dispatcher.BeginInvoke(() => { if (ChatInput.IsEnabled) ChatInput.Focus(); }, DispatcherPriority.Loaded);
        UpdateScene();
    }

    // ---------- Verlauf für „Zurück“ (Profil) ----------
    private string _page = "play";
    private bool _navBack;
    private readonly List<(string Page, string Profile)> _pageBack = new();

    /// <summary>Aktuelle Seite merken, bevor eine andere angezeigt wird (beim Profil auch, wessen Profil).</summary>
    private void PushPageHistory()
    {
        _pageBack.Add((_page, _page == "profile" ? _pfName : ""));
        if (_pageBack.Count > 20) _pageBack.RemoveAt(0);
    }

    private void PfBack_Click(object sender, RoutedEventArgs e)
    {
        var (page, profile) = _pageBack.Count > 0 ? _pageBack[^1] : ("play", "");
        if (_pageBack.Count > 0) _pageBack.RemoveAt(_pageBack.Count - 1);
        _navBack = true;
        try
        {
            if (page == "profile" && profile != "") _ = OpenProfileAsync(profile);
            else ShowPage(page == "profile" ? "play" : page);
        }
        finally { _navBack = false; }
    }

    private static void FadeIn(UIElement el)
    {
        var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
        el.BeginAnimation(OpacityProperty, anim);
    }

    private void PlayNav_Click(object sender, RoutedEventArgs e) => ShowPage("play");
    private void SettingsNav_Click(object sender, RoutedEventArgs e) => ShowPage("settings");
    private void TransNav_Click(object sender, RoutedEventArgs e) => ShowPage("trans");
    private void SetupNav_Click(object sender, RoutedEventArgs e) => OpenSetup();
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Close_Click(object sender, RoutedEventArgs e) => CloseOrHide();
    private void Creator_Click(object sender, RoutedEventArgs e) => OpenUrl(CreatorUrl);
    private void Tech_Click(object sender, RoutedEventArgs e) => OpenUrl(TechUrl);
    private void Discord_Click(object sender, RoutedEventArgs e) { if (DiscordValid) OpenUrl(_cfg.DiscordUrl); }

    /// <summary>Nur echte Discord-Einladungen werden als Link angeboten.</summary>
    private bool DiscordValid => Regex.IsMatch(_cfg.DiscordUrl ?? "", @"^https://(discord\.gg/|discord\.com/invite/)[A-Za-z0-9-]{2,32}$");

    private void LogToggle_Click(object sender, RoutedEventArgs e)
    {
        LogPanel.Visibility = LogPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        LogToggle.Content = Loc.T(LogPanel.Visibility == Visibility.Visible ? "log_hide" : "log_show");
    }

    /// <summary>Öffnet nur https-Adressen im Standardbrowser und protokolliert das.</summary>
    internal static void OpenUrl(string url)
    {
        if (UiTestMode.Active) { UiTestMode.Log("OPEN URL blocked (no browser in UI test mode): " + url); return; }
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return;
        ActivityLog.Net($"browser: {u.Host}");
        try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch (Exception ex) { Services.Log.Write("open url: " + ex.Message); }
    }

    private void OpenSetup()
    {
        var wiz = new SetupWindow(_u, _cfg) { Owner = this };
        wiz.ShowDialog();
        _u = SettingsService.Load();
        _s = RoeSettings.Load();
        RefreshAll();
        ShowPage("play");
    }

    // ---------- Sprache ----------
    private bool _gameRunning;

    private void OnLanguageChanged()
    {
        RefreshAll();
        LoadAccounts(); // Eintrag „Neues Konto anlegen“ und Hinweise in der neuen Sprache
        RenderStreams();
        RefreshSuitNames();
        RefreshMinesEndText();
        if (_busy)
        {
            // Während Verbindung/Spiel: Knopf und Statuszeile in der neuen Sprache (die Zeile im Protokoll bleibt wie geschrieben)
            PlayButton.Content = Loc.T(_gameRunning ? "play_running" : "play_connecting");
            StatusText.Text = Loc.T(_gameRunning ? "play_running" : "play_connecting");
        }
        LogToggle.Content = Loc.T(LogPanel.Visibility == Visibility.Visible ? "log_hide" : "log_show");
        ShowUpdate();
        RenderNews();
        _transBuilt = false;
        if (TransPage.Visibility == Visibility.Visible) BuildTransparencyPage();
        if (SettingsPage.Visibility == Visibility.Visible) LoadSettingsPage();
        if (MailPage.Visibility == Visibility.Visible) _ = LoadMailAsync();
        _ = RefreshServerAsync();
    }

    // ---------- Gesamtansicht ----------
    private void RefreshAll()
    {
        (_gameBase, var dx12) = GameFiles.SplitFolder(_s.Client);
        var hasX = _gameBase != "" && RoePaths.IsClient(Path.Combine(_gameBase, "XVersion"));
        _updating = true;
        try
        {
            Dx12Box.Visibility = hasX ? Visibility.Visible : Visibility.Collapsed;
            Dx12Box.IsChecked = dx12 && hasX;
            VoiceBox.IsChecked = _s.Voice != false;
        }
        finally { _updating = false; }

        var ready = HasGame;
        ReadyText.Text = Loc.T(ready ? "ready_ok" : "ready_no");
        SetupBanner.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        AdoptButton.Visibility = !ready && _steam != null ? Visibility.Visible : Visibility.Collapsed;
        SteamPlayButton.Visibility = ready && _steam != null ? Visibility.Visible : Visibility.Collapsed;
        BannerText.Text = !ready && _steam != null ? Loc.T("banner_steam", _steam.Path) : Loc.T("banner_setup");
        // Nach abgeschlossener Einrichtung verschwindet der Menüpunkt; der Assistent bleibt über die Einstellungen erreichbar.
        SetupNav.Visibility = ready && _u.SetupDone ? Visibility.Collapsed : Visibility.Visible;
        VersionText.Text = Loc.T("side_version", UpdateService.Current.ToString(3));
        DiscordButton.Visibility = DiscordValid ? Visibility.Visible : Visibility.Collapsed;
        SideReportButton.Visibility = ReportService.Configured(_cfg.SupportUrl) ? Visibility.Visible : Visibility.Collapsed;
        if (!_busy) { PlayButton.Content = Loc.T("btn_play"); StatusText.Text = ready ? Loc.T("ready_line") : ""; }
        PlayButton.IsEnabled = ready && !_busy && !_installing;
        LoadServers();
    }

    private IEnumerable<ServerEntry> ConfigServers()
    {
        try
        {
            var p = AppPaths.Bundled("servers.json");
            if (File.Exists(p)) return JsonSerializer.Deserialize<ServerList>(File.ReadAllText(p), Json.Options)?.Servers ?? new();
        }
        catch (Exception ex) { Services.Log.Write("servers.json: " + ex.Message); }
        return Enumerable.Empty<ServerEntry>();
    }

    private void LoadServers(string? select = null)
    {
        var list = new List<RoeServer>(_s.Servers);
        foreach (var c in ConfigServers().Where(c => c.Host != ""))
            if (_s.Find(c.Host) == null) list.Add(new RoeServer { Address = c.Host, Name = c.Name });
        if (list.Count == 0) list.Add(new RoeServer { Address = "roe-os.de", Name = "ROE-OS" });

        // Auswahl: ausdrücklich gewünschter Server, sonst der bisher gewählte, sonst der zuletzt im Launcher gewählte
        // (wichtig für den Start über Steam: die neue Instanz soll denselben Server nehmen wie die alte).
        var keep = select ?? SelectedServer?.Address ?? (_u.LastServer != "" ? _u.LastServer : null);
        _loadingServers = true;
        ServerBox.ItemsSource = list;
        ServerBox.SelectedItem = list.FirstOrDefault(s => keep != null && RoePaths.ServerFolderName(s.Address) == RoePaths.ServerFolderName(keep)) ?? list[0];
        _loadingServers = false;
        RememberServer();
    }

    private bool _loadingServers;

    /// <summary>Gewählten Server merken und den Löschen-Knopf nur für selbst hinzugefügte Server zeigen.</summary>
    private void RememberServer()
    {
        var sv = SelectedServer;
        RemoveServerButton.Visibility = sv != null && IsUserServer(sv) ? Visibility.Visible : Visibility.Collapsed;
        if (sv == null || _loadingServers || RoePaths.ServerFolderName(_u.LastServer) == RoePaths.ServerFolderName(sv.Address)) return;
        _u.LastServer = sv.Address;
        SettingsService.Save(_u);
    }

    /// <summary>Mitgelieferte Server (Config\servers.json) bleiben immer in der Liste.</summary>
    private bool IsUserServer(RoeServer sv) =>
        !ConfigServers().Any(c => RoePaths.ServerFolderName(c.Host) == RoePaths.ServerFolderName(sv.Address));

    private void RemoveServer_Click(object sender, RoutedEventArgs e)
    {
        var sv = SelectedServer;
        if (sv == null || _busy || !IsUserServer(sv)) return;
        if (Dlg.Show(this, Loc.T("dlg_remove_server", sv.Label), Loc.T("dlg_server"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        var key = RoePaths.ServerFolderName(sv.Address);
        ChangeSettings(s => s.Servers = s.Servers.Where(x => RoePaths.ServerFolderName(x.Address) != key).ToList());
        if (RoePaths.ServerFolderName(_u.LastServer) == key) { _u.LastServer = ""; SettingsService.Save(_u); }
        AddLog(Loc.T("log_server_removed", sv.Address));
        ServerBox.SelectedItem = null;
        LoadServers();
    }

    // ---------- Server & Konten ----------
    private string? _identityKey;   // Server + Konto, für die Chat, Postfach und Tickets gerade geladen sind
    private bool _loadingAccounts;

    /// <summary>Nur bei wirklich anderem Server oder Konto zurücksetzen (nicht, wenn die Listen nach Spiel oder Sprachwechsel neu geladen werden).</summary>
    private void ApplyIdentity()
    {
        var acc = SelectedAccount?.Account;
        var key = (SelectedServer is { } sv ? RoePaths.ServerFolderName(sv.Address) : "") + "|" + acc?.Name + "|" + acc?.Token;
        if (!IsInitialized || key == _identityKey) return;
        var first = _identityKey == null;
        _identityKey = key;
        ResetSocial();
        OnProfileIdentityChanged();
        ResetTickets(recheck: !first);   // beim Start fragt InitTickets selbst (verzögert)
    }

    private void ServerBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SelectedServer == null) return;
        RememberServer();
        LoadAccounts();
        _ = RefreshServerAsync();
        ApplyIdentity();   // falls die Kontoauswahl kein Ereignis ausgelöst hat
        _ = UpdatePresenceAsync();
        if (IsInitialized && _ticketAt != DateTime.MinValue) _ = CheckTicketsAsync(true);
        if (IsInitialized) _ = RefreshTournamentsAsync();
    }

    private void LoadAccounts()
    {
        var sv = SelectedServer;
        if (sv == null) return;
        var keep = SelectedAccount?.Account;
        var accounts = AccountStore.Read(RoePaths.AccountFolder(sv.Address));
        // Spiel gefunden und schon ein Konto angelegt (z. B. über join-roe-os oder einen anderen Launcher): Einrichtung gilt als erledigt.
        if (!_u.SetupDone && accounts.Count > 0 && HasGame)
        {
            _u.SetupDone = true; SettingsService.Save(_u);
            SetupNav.Visibility = Visibility.Collapsed;
        }
        var items = accounts.Select(a => new AccountItem(a, a.Token == "" ? Loc.T("acct_nokey", a.Name) : a.Name)).ToList();
        items.Add(new AccountItem(null, Loc.T("acct_new")));
        _loadingAccounts = true;   // beim Austauschen der Liste ist kurz nichts ausgewählt
        try
        {
            AccountBox.ItemsSource = items;
            // Gleiches Konto auch nach einer Umbenennung wiederfinden (der Token bleibt gleich)
            AccountBox.SelectedItem = items.FirstOrDefault(i => keep != null && i.Account != null && i.Account.Token == keep.Token && (keep.Token != "" || i.Account.Name == keep.Name)) ?? items[0];
        }
        finally { _loadingAccounts = false; }
    }

    private void AccountBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingAccounts && AccountBox.SelectedItem == null) return;   // nur Zwischenstand beim Neuladen
        _roleToken++;   // laufende Rollenabfrage des vorigen Kontos verwerfen
        AdminButton.Visibility = Visibility.Collapsed;
        ReplaysButton.Visibility = Visibility.Collapsed;
        // Turniere: für jeden Server mit Domain (die Liste ist öffentlich; Einchecken braucht ein Konto)
        TournamentsNav.Visibility = TournamentService.Host(SelectedServer?.Address) != null ? Visibility.Visible : Visibility.Collapsed;
        var item = SelectedAccount;
        AccountHint.Text = item?.Account == null ? Loc.T("acct_new_hint") : "";
        AccountHint.Visibility = AccountHint.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        if (item?.Account is { Token: not "" }) _ = RefreshRoleAsync(item.Account);
        ApplyIdentity();
        if (IsInitialized) _ = RefreshTournamentsAsync();
    }

    // ---------- Serverstatus ----------
    private void ClearStats(string message)
    {
        TotalOnline.Text = TotalQueue.Text = TotalMatches.Text = "–";
        RegionList.ItemsSource = null;
        QueueList.ItemsSource = null;
        QueuePanel.Visibility = Visibility.Collapsed;
        StatEmpty.Text = message;
        StatEmpty.Visibility = message == "" ? Visibility.Collapsed : Visibility.Visible;
        StatUpdated.Text = "";
    }

    private void ShowStats(string? info, List<AccountClient.RegionStat> regions)
    {
        var values = AccountClient.InfoValues(info);
        var live = regions.Where(r => !r.Down).ToList();
        int Pick(string key, Func<AccountClient.RegionStat, int> sum) => AccountClient.Total(values, live, key, sum);

        if (values.Count == 0 && regions.Count == 0) { ClearStats(Loc.T("stat_nodata")); return; }
        TotalOnline.Text = Pick("players", r => r.Online).ToString("N0");
        TotalQueue.Text = Pick("waiting", r => r.Searching).ToString("N0");
        TotalMatches.Text = Pick("matches", r => r.Matches).ToString("N0");

        var muted = (Brush)FindResource("MutedBrush");
        var orange = (Brush)FindResource("OrangeBrush");
        RegionList.ItemsSource = regions.Select(r => WithLive(new RegionVm(
            HoursLtr(r.Title),
            Loc.T(r.Down ? "stat_offline" : "stat_online"),
            r.Down ? BadBrush : r.Online > 0 ? orange : muted,
            r.Down ? 0.55 : 1.0,
            r.Down ? "–" : r.Online.ToString("N0"), Loc.T("stat_online"),
            r.Down ? "–" : r.Searching.ToString("N0"), Loc.T("stat_queue"),
            r.Down ? "–" : r.Matches.ToString("N0"), Loc.T("stat_matches"),
            r.ModeList.Select(m => new ModeChip(m.Mode, m.Count.ToString("N0"), "", Visibility.Collapsed)).ToList(),
            r.Down || r.ModeList.Count == 0 ? Visibility.Collapsed : Visibility.Visible) { Key = RegionKey(r.Title), StateVisibility = r.Down ? Visibility.Visible : Visibility.Collapsed })).ToList();

        // Warteschlangen des ganzen Servers (aus INFO): Modus, Suchende, maximale Wartezeit
        var queues = AccountClient.InfoQueues(info);
        if (info != null || regions.Count == 0)
        {
            QueueList.ItemsSource = queues.Select(q => new ModeChip(q.Mode, q.Count.ToString("N0"), Loc.T("stat_wait", q.Seconds), Visibility.Visible)).ToList();
            QueuePanel.Visibility = queues.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        var notes = new List<string>();
        if (AccountClient.Restarting(info)) { notes.Add(Loc.T("info_restart")); _restartSeen = DateTime.UtcNow; }
        StatEmpty.Text = string.Join("\n", notes);
        StatEmpty.Visibility = notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        StatUpdated.Text = Loc.T("stat_updated", Dates.TimeSeconds(DateTime.Now));
    }

    private async Task RefreshServerAsync()
    {
        var token = ++_serverToken;
        var sv = SelectedServer;
        if (sv == null) return;
        ServerStatus.Text = Loc.T("stat_connecting");
        ShowPing(null);
        ClearStats("");
        try
        {
            var ips = await PlayService.ResolveIpsAsync(PlayService.ServerHost(sv.Address));
            var c = await AccountClient.ConnectAsync(ips[0], RoePaths.AccountFolder(sv.Address), ips, false);
            if (token != _serverToken) return;
            _serverIp = ips[0]; _serverAddress = sv.Address;
            if (c.Info == null) { ServerStatus.Text = Loc.T("stat_noreply"); ClearStats(Loc.T("stat_nodata")); return; }
            if (c.TooOld != "") { ServerStatus.Text = c.TooOld; return; }
            if (c.Name != "")
            {
                var fresh = RoeSettings.Load();
                if (fresh.SetServerName(sv.Address, c.Name)) { fresh.Save(); _s = fresh; }
            }
            ServerStatus.Text = Loc.T("stat_reachable") + (c.Notice != null ? "\n" + c.Notice : "");
            ShowStats(c.Info, c.Regions);
            _ = UpdatePingAsync();
        }
        catch (Exception ex)
        {
            if (token != _serverToken) return;
            if (RestartLikely) { ShowRestarting(); return; }
            ServerStatus.Text = Loc.T("stat_unreachable", ex.Message);
            ClearStats(Loc.T("stat_noreply"));
        }
    }

    private async void StatsRefresh_Click(object sender, RoutedEventArgs e)
    {
        // Manuelles Aktualisieren: den 5-min-Merker für nicht auflösbare Namen vergessen
        if (SelectedServer != null) try { PlayService.ForgetDnsFailure(PlayService.ServerHost(SelectedServer.Address)); } catch { }
        if (_busy) { await StatsTickAsync(true); return; }
        await RefreshServerAsync();
    }

    /// <summary>
    /// Spielmodus: Während das Spiel läuft, fragt der Launcher im Hintergrund nichts ab (kein Ruckeln auf schwächeren PCs).
    /// Holt man den Launcher aber nach vorn (Alt+Tab), aktualisiert er sich wie gewohnt; Knöpfe zum Aktualisieren gehen immer.
    /// </summary>
    private bool LookingDuringGame => _gameRunning && IsActive && WindowState != WindowState.Minimized;

    /// <summary>Gerade beim Beitreten oder im Spiel ohne dass der Launcher vorne ist: nichts abfragen.</summary>
    private bool HoldPolling => _busy && !LookingDuringGame;

    /// <summary>Alle 15 s die Zahlen des gewählten Servers aktualisieren (nicht während eines Beitritts).</summary>
    private async Task StatsTickAsync(bool force = false)
    {
        // Server nicht erreicht (_serverIp leer) oder Auswahl wechselte ohne Erfolg: nicht überspringen, sondern erneut verbinden
        if ((_serverIp == null || SelectedServer?.Address != _serverAddress) && !HoldPolling && !Away && PlayPage.Visibility == Visibility.Visible && SelectedServer != null)
        {
            // höchstens jede Minute neu verbinden, sonst flackert die Anzeige alle 15 s
            if (!force && DateTime.UtcNow < _serverRetryAt) return;
            _serverRetryAt = DateTime.UtcNow.AddMinutes(1);
            await RefreshServerAsync(); return;
        }
        if ((_busy && !(force && _gameRunning) && !LookingDuringGame) || Away || PlayPage.Visibility != Visibility.Visible || _serverIp == null || SelectedServer?.Address != _serverAddress) return;
        try
        {
            var folder = RoePaths.AccountFolder(_serverAddress!);
            var info = await AccountClient.InvokeAsync(_serverIp, folder, "INFO");
            var stats = await AccountClient.StatsAsync(_serverIp, folder);
            if ((!_busy || _gameRunning) && SelectedServer?.Address == _serverAddress)
            {
                if (ServerStatus.Text == Loc.T("stat_restarting")) ServerStatus.Text = Loc.T("stat_reachable");   // wieder da
                ShowStats(info, AccountClient.ParseStats(stats));
            }
            await UpdatePingAsync();
        }
        catch
        {
            // beim nächsten Takt erneut; kündigte der Server einen Neustart an, das statt alter Zahlen zeigen
            if (RestartLikely && SelectedServer?.Address == _serverAddress) ShowRestarting();
        }
    }

    /// <summary>Der Server hat in den letzten 15 Minuten einen Neustart angekündigt (INFO restarting=1).</summary>
    private DateTime _restartSeen = DateTime.MinValue;
    private bool RestartLikely => DateTime.UtcNow - _restartSeen < TimeSpan.FromMinutes(15);

    private void ShowRestarting()
    {
        ServerStatus.Text = Loc.T("stat_restarting");
        ClearStats(Loc.T("stat_restarting"));
    }

    private async Task RefreshRoleAsync(RoeAccount account, int retries = 3)
    {
        var token = ++_roleToken;
        var sv = SelectedServer;
        if (sv == null) return;
        var role = "";
        try
        {
            var ips = await PlayService.ResolveIpsAsync(PlayService.ServerHost(sv.Address));
            role = await AccountClient.RoleOfAsync(ips[0], RoePaths.AccountFolder(sv.Address), account);
            if (token != _roleToken) return;
            // Server WebUI (Profil, Teams, Turniere, eigene Räume, Waffenstatistik; Staff-Werkzeuge für GMs) für jedes
            // Konto, das der Server auf seine Webseite lässt (wie in Barrufets join-roe-os, 14.12.2026)
            if (role is "gm" or "admin" or "editor" or "public")
            {
                // Seit 15.12. ist alles eine Seite (roe-os.de/app). Ein Knopf für alle Rollen, gleich benannt wie in
                // Barrufets Launcher („Server Website“), damit der Support bei beiden „der Knopf neben Spielen“ sagen kann.
                AdminButtonText.Text = Loc.T("btn_server_web").ToUpper(System.Globalization.CultureInfo.CurrentCulture);
                AdminButton.ToolTip = Loc.T("btn_server_web_tip");
                AdminButton.Visibility = Visibility.Visible;
                ReplaysButtonText.Text = Loc.T("btn_replays").ToUpper(System.Globalization.CultureInfo.CurrentCulture);
                ReplaysButton.Visibility = Visibility.Visible;
            }
        }
        catch { /* keine Admin-Seite anzeigen */ }
        // Keine brauchbare Antwort (Netz, Limit): später erneut fragen, sonst fehlen die Knöpfe bis zum Neustart
        if (role != "" || retries <= 0) return;
        await Task.Delay(TimeSpan.FromSeconds(60));
        if (token == _roleToken) await RefreshRoleAsync(account, retries - 1);
    }

    private async void AddServer_Click(object sender, RoutedEventArgs e)
    {
        var input = InputDialog.Ask(this, Loc.T("dlg_add_server"));
        if (input == null) return;
        var address = Regex.Replace(input.Trim(), @"^https?://", "").TrimEnd('/');
        try
        {
            if (!Regex.IsMatch(address, @"^[A-Za-z0-9._:\[\]-]{1,255}$")) throw new InvalidOperationException(Loc.T("dlg_bad_chars"));
            PlayService.ServerHost(address);
        }
        catch (Exception ex) { Dlg.Show(this, ex.Message, Loc.T("dlg_server"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        // Name prüfen, bevor er gespeichert wird (z. B. „BB-ROE“ statt einer Adresse)
        try
        {
            var host = PlayService.ServerHost(address);
            PlayService.ForgetDnsFailure(host);
            await PlayService.ResolveIpsAsync(host);
        }
        catch (Exception ex)
        {
            if (Dlg.Show(this, ex.Message + "\n\n" + Loc.T("dlg_add_anyway"), Loc.T("dlg_server"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        }
        ChangeSettings(s => s.AddUse(address));
        LoadServers(address);
    }

    private async void Diagnose_Click(object sender, RoutedEventArgs e)
    {
        ShowPage("trans");
        await RunDiagnosticAsync();
    }

    private async void Admin_Click(object sender, RoutedEventArgs e) => await OpenAdminPageAsync(null);

    /// <summary>„Replays ansehen“: dieselbe Seite, direkt auf „Meine Matches“.</summary>
    private async void Replays_Click(object sender, RoutedEventArgs e) => await OpenAdminPageAsync("my");

    /// <summary>„Turniere“: eigene Seite mit den Turnieren des Servers (Anmelden/Einchecken über ROE-OS).</summary>
    private void TournamentsNav_Click(object sender, RoutedEventArgs e) => ShowPage("tournaments");

    private bool _adminBusy;

    private async Task OpenAdminPageAsync(string? fragment)
    {
        var sv = SelectedServer; var acc = SelectedAccount?.Account;
        if (sv == null || acc == null || _adminBusy) return;
        _adminBusy = true;   // Doppelklick: nicht zwei Rückfragen übereinander
        try
        {
            var host = PlayService.ServerHost(sv.Address);
            var ips = await PlayService.ResolveIpsAsync(host);
            var (url, problem) = await AccountClient.AdminLinkAsync(ips[0], RoePaths.AccountFolder(sv.Address), host, acc);
            if (url == "") { Dlg.Show(this, problem, Loc.T("dlg_admin"), MessageBoxButton.OK, MessageBoxImage.Information); return; }
            var u = new Uri(url);
            // Der Link enthält ein Einmal-Ticket: Ziel vorher anzeigen (ohne Ticket).
            var (confirm, title) = fragment switch { "my" => ("btn_replays_confirm", "btn_replays"), "tournaments" => ("tour_confirm", "nav_tournaments"), _ => ("dlg_admin_confirm", "dlg_admin") };
            if (Dlg.Show(this, Loc.T(confirm, $"{u.Scheme}://{u.Authority}"), Loc.T(title), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            // Seite in der Sprache des Launchers öffnen (der Server kennt en, da, de, fr, es, ru, pt; sonst Englisch)
            var lang = Loc.Lang is "de" or "ru" ? Loc.Lang : "en";
            var ub = new UriBuilder(u);
            if (!ub.Query.Contains("lang=", StringComparison.Ordinal)) ub.Query = (ub.Query.TrimStart('?') is { Length: > 0 } q ? q + "&" : "") + "lang=" + lang;
            if (fragment != null) ub.Fragment = fragment;
            u = ub.Uri;
            ActivityLog.Net($"browser: {u.Host} ({(fragment == "my" ? "replays" : fragment == "tournaments" ? "tournaments" : "admin page")}, one-time login)");
            Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) { Dlg.Show(this, ex.Message, Loc.T("dlg_admin"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { _adminBusy = false; }
    }

    // ---------- Optionen ----------
    /// <summary>Beim Spielstart lädt und speichert PlayService eigene Einstellungen: darum frisch laden, ändern, speichern, übernehmen.</summary>
    private void ChangeSettings(Action<RoeSettings> change)
    {
        var fresh = RoeSettings.Load();
        change(fresh);
        fresh.Save();
        _s = fresh;
    }

    private void Voice_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        var voice = VoiceBox.IsChecked == true;
        ChangeSettings(s => s.Voice = voice);
    }

    private void Dx12_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        // Die Wahl steckt im gespeicherten Spielordner (…\XVersion = DirectX 12). Ohne Speichern setzte die nächste
        // Aktualisierung den Haken wieder auf den alten Stand, und das Spiel startete weiter mit DirectX 12.
        if (_gameBase != "")
        {
            var dx12 = Dx12Box.IsChecked == true;
            var client = dx12 ? Path.Combine(_gameBase, "XVersion") : _gameBase;
            ChangeSettings(s => s.Client = client);
            ActivityLog.Sys("DirectX 12 " + (dx12 ? "on" : "off"));
        }
        PlayButton.IsEnabled = HasGame && !_busy && !_installing;
    }

    private async void Adopt_Click(object sender, RoutedEventArgs e)
    {
        if (_steam == null) return;
        try
        {
            var path = _steam.Path;
            await Task.Run(() => GameFiles.ValidateClient(path));
            ChangeSettings(s => s.Client = path);
            _u.SetupDone = true; SettingsService.Save(_u);
            RefreshAll();
        }
        catch (Exception ex) { Dlg.Show(this, ex.Message, Loc.T("dlg_steam"), MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    // ---------- Spielen ----------
    private void AddLog(string text)
    {
        Services.Log.Write(text);
        Dispatcher.BeginInvoke(() =>
        {
            StatusText.Text = text;
            AppendCapped(LogBox, $"[{DateTime.Now:HH:mm:ss}] {text}");
        });
    }

    private async void Play_Click(object sender, RoutedEventArgs e) => await PlayAsync();

    /// <summary>Namen der nutzbaren Konten für die Rückfrage (höchstens drei). Konten ohne Schlüssel zählen nicht, mit ihnen kann man nicht spielen.</summary>
    internal static string ExistingAccounts(IEnumerable<RoeAccount?> accounts)
    {
        var names = accounts.Where(a => a is { Token: not "" }).Select(a => a!.Name).ToList();
        return string.Join(", ", names.Take(3)) + (names.Count > 3 ? " …" : "");
    }

    private bool _playStarting;
    private DateTime _serverRetryAt = DateTime.MinValue;

    /// <summary>Vom Klick bis nach dem Spielende, auch während Rückfragen: Solange gibt es keinen zweiten Start.</summary>
    private bool _playActive;
    /// <summary>Bis dahin wird ein verspäteter Start über Steam verworfen, weil der Spieler inzwischen abgebrochen hat.</summary>
    private DateTime _steamIgnoreUntil = DateTime.MinValue;

    /// <summary>
    /// Spiel starten (Knopf SPIELEN oder Start über Steam). true, wenn das Spiel gelaufen ist. Wartet ein Steam-Helfer, zählt
    /// Steam die Spielzeit bis zum Ende dieses Starts, egal ob ihn der Countdown oder der Knopf ausgelöst hat.
    /// </summary>
    private async Task<bool> PlayAsync()
    {
        if (_playActive) return false;
        _playActive = true;
        _steamPending = false;   // ein noch wartender Start über Steam ist damit erledigt, seine Spielzeit zählt mit
        var steamUntil = _steamClicked == DateTime.MinValue ? DateTime.MinValue : _steamClicked.AddMinutes(2);   // so lange gilt ein Klick auf „Über Steam“
        _steamClicked = DateTime.MinValue;
        _steamTimer.Stop();   // SPIELEN während des Countdowns: gleich los
        SteamBanner.Visibility = Visibility.Collapsed;
        var played = false;
        try { return played = await PlayOnceAsync(); }
        finally
        {
            _playActive = false;
            if (!played && _steamSession == null) _steamIgnoreUntil = steamUntil;
            EndSteamSession();
        }
    }

    private async Task<bool> PlayOnceAsync()
    {
        if (UiTestMode.Active) { UiTestMode.Log("PLAY blocked (no game start in UI test mode)"); return false; }
        if (_busy || _installing || _playStarting) return false;
        if (_namesBusy)
        {
            // Namensabgleich schreibt die Konten: erst abwarten (Knopf solange gesperrt, damit kein zweiter Start wartet)
            _playStarting = true; PlayButton.IsEnabled = false;
            try { for (var i = 0; i < 150 && _namesBusy; i++) await Task.Delay(100); }
            finally { _playStarting = false; PlayButton.IsEnabled = HasGame && !_busy && !_installing; }
            if (_namesBusy) { ReadyText.Text = Loc.T("play_wait_names"); return false; }
        }
        if (_busy || _installing) return false;
        var folder = GameFiles.ChooseFolder(_gameBase, Dx12Box.IsChecked == true, out var problem);
        if (folder == null) { Dlg.Show(this, problem, Loc.T("dlg_gamefolder"), MessageBoxButton.OK, MessageBoxImage.Warning); return false; }
        var sv = SelectedServer;
        if (sv == null) { Dlg.Show(this, Loc.T("dlg_choose_server"), Loc.T("dlg_server"), MessageBoxButton.OK, MessageBoxImage.Information); return false; }
        var item = SelectedAccount;
        // Wer schon ein Konto hat, legt oft nur aus Versehen ein weiteres an: nachfragen, Vorauswahl ist Abbrechen
        if (item?.Account == null && ExistingAccounts(AccountBox.Items.OfType<AccountItem>().Select(i => i.Account)) is { Length: > 0 } names)
        {
            if (Dlg.Show(this, Loc.T("dlg_newacct_ask", names), Loc.T("dlg_newacct_title"), MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No, Loc.T("dlg_newacct_yes"), Loc.T("btn_cancel")) != MessageBoxResult.Yes) return false;
        }

        if (_s.Firewall == null)
        {
            var fw = Dlg.Show(this, Loc.T("dlg_fw_ask"), Loc.T("dlg_firewall"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            ChangeSettings(s => s.Firewall = fw);
        }

        var ok = false;
        _busy = true;
        PlayButton.IsEnabled = false;
        PlayButton.Content = Loc.T("play_connecting");
        try
        {
            var svc = new PlayService(new WpfPrompt(this), AddLog,
                text => Dispatcher.BeginInvoke(() => { StatEmpty.Text = text; StatEmpty.Visibility = Visibility.Visible; }),
                regions => Dispatcher.BeginInvoke(() => ShowStats(null, regions)),
                running => Dispatcher.BeginInvoke(() =>
                {
                    _gameRunning = running;
                    UpdateScene();
                    // Gerade erst angelegtes Konto sofort übernehmen, nicht erst nach Spielende (Server Website, Replays, Freunde, Post)
                    if (running && SelectedAccount?.Account is not { Token: not "" }) LoadAccounts();
                    PlayButton.Content = Loc.T(running ? "play_running" : "btn_play");
                    _ = UpdatePresenceAsync();
                    // Spielmodus: minimiert zeichnet Windows das Fenster nicht, das Spiel hat die Leistung für sich
                    if (running && _u.MinimizeOnPlay) WindowState = WindowState.Minimized;
                }),
                problem => Dispatcher.BeginInvoke(() => ShowConnectionProblem(problem)));
            _connectionDismissed = false;
            var name = await svc.RunAsync(new PlayOptions
            {
                Client = folder, Server = sv.Address, Account = item?.Account, NewAccount = item?.Account == null,
                UseVoice = VoiceBox.IsChecked == true, SkipFileCheck = _u.SkipFileCheck, SteamAppId = _cfg.SteamAppId
            });
            AddLog(Loc.T("play_done", name));
            ok = true;
        }
        catch (OperationCanceledException) { AddLog(Loc.T("play_cancelled")); }
        catch (Exception ex)
        {
            AddLog(Loc.T("play_error", ex.Message));
            Services.Log.Write(ex.ToString());
            Dlg.Show(this, ex.Message, Loc.T("dlg_play_failed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _busy = false;
            _gameRunning = false;
            UpdateScene();
            RenderCards();
            _ = UpdatePresenceAsync();
            _ = RefreshTournamentsAsync();
            _s = RoeSettings.Load();
            var status = StatusText.Text;
            RefreshAll();
            StatusText.Text = status;
            LoadAccounts();
            _ = RefreshNamesAsync();   // im Spiel umbenannt? (Protokoll 1.1)
            _ = RefreshMailCountAsync(true);   // Post und Belohnungen aus der Zeit im Spiel
            if (ok) { _u.PlayCount++; SettingsService.Save(_u); _ = Dispatcher.BeginInvoke(ShowStarHintOnce, System.Windows.Threading.DispatcherPriority.ApplicationIdle); }
        }
        return ok;
    }

    // ---------- Updates ----------
    private async Task CheckUpdatesAsync(bool manual)
    {
        if (!UpdateService.Configured(_cfg.UpdateRepo))
        {
            if (manual) UpdateState.Text = Loc.T("upd_off");
            return;
        }
        if (manual) { UpdateCheckButton.IsEnabled = false; UpdateState.Text = Loc.T("upd_checking"); UpdateState.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); }
        try
        {
            _update = await UpdateService.CheckAsync(_cfg.UpdateRepo);
            ShowUpdate();
            if (manual)
            {
                UpdateState.Text = _update != null ? Loc.T("upd_available", _update.Latest.ToString(3)) : "\u2714  " + Loc.T("upd_uptodate", UpdateService.Current.ToString(3));
                UpdateState.Foreground = _update != null ? (Brush)FindResource("OrangeBrush") : new SolidColorBrush(Color.FromRgb(0x7F, 0xD6, 0xA0));
                if (_update == null && Away) Toast.Show("RoE Community Launcher", Loc.T("upd_uptodate", UpdateService.Current.ToString(3)), "R", BringToFront, null, Toast.Green);
            }

            // Einmal je Version beim Start nachfragen (manuell immer)
            if (_update != null && _update.CanInstall && !_busy && (manual || _u.UpdatePrompted != _update.Latest.ToString(3)))
            {
                _u.UpdatePrompted = _update.Latest.ToString(3);
                SettingsService.Save(_u);
                if (Dlg.Show(this, Loc.T("upd_prompt", _update.Latest.ToString(3), UpdateService.Current.ToString(3)), Loc.T("upd_prompt_title"),
                        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    await InstallUpdateAsync();
            }
        }
        catch (Exception ex)
        {
            Services.Log.Write("update check: " + ex.Message);
            if (manual) UpdateState.Text = Loc.T("upd_failed", ex.Message);
        }
        finally { if (manual && !_installing) UpdateCheckButton.IsEnabled = true; }
    }

    /// <summary>Hinweise auf eine neue Version: Leiste auf der Spielen-Seite und Knopf in der Seitenleiste.</summary>
    private void ShowUpdate()
    {
        var v = _update?.Latest.ToString(3);
        UpdateBanner.Visibility = _update != null ? Visibility.Visible : Visibility.Collapsed;
        SideUpdateButton.Visibility = _update != null ? Visibility.Visible : Visibility.Collapsed;
        if (_update == null || _installing) return;
        UpdateText.Text = Loc.T("upd_banner", v!);
        SideUpdateButton.Content = Loc.T("side_update", v!).ToUpper(UiCulture);
        UpdateNowButton.Visibility = _update.CanInstall ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void UpdateNow_Click(object sender, RoutedEventArgs e)
    {
        if (_update == null) return;
        if (!_update.CanInstall)
        {
            // Das Paket war beim letzten Prüfen evtl. noch nicht angehängt (Pipeline lief noch): jetzt erneut nachsehen.
            try { _update = await UpdateService.CheckAsync(_cfg.UpdateRepo) ?? _update; ShowUpdate(); }
            catch (Exception ex) { Services.Log.Write("update recheck: " + ex.Message); }
            if (!_update.CanInstall) { OpenUrl(_update.Url); return; }
        }
        ShowPage("play");
        await InstallUpdateAsync();
    }

    /// <summary>Update laden, prüfen, einspielen und neu starten. Bei Fehlern bleibt alles beim Alten.</summary>
    private async Task InstallUpdateAsync()
    {
        if (_update == null || _installing) return;
        if (_busy || _playActive) { Dlg.Show(this, Loc.T("upd_game_running"), Loc.T("upd_prompt_title"), MessageBoxButton.OK, MessageBoxImage.Information); return; }
        _installing = true;
        // Der Steam-Helfer läuft aus demselben Ordner und hält die Programmdateien fest: erst beenden lassen
        _steamTimer.Stop();
        SteamBanner.Visibility = Visibility.Collapsed;
        _steamPending = false;
        if (_steamSession != null) AddLog(Loc.T("steam_cancelled"));
        EndSteamSession();
        for (var i = 0; i < 25 && SteamHelper.Running; i++) await Task.Delay(200);
        if (SteamHelper.Running)   // das Spiel läuft noch, der Launcher wurde zwischendurch neu geöffnet
        {
            _installing = false;
            Dlg.Show(this, Loc.T("upd_game_running"), Loc.T("upd_prompt_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        UpdateNowButton.IsEnabled = SideUpdateButton.IsEnabled = PlayButton.IsEnabled = false;
        // Der Balken steht auf der Spielen-Seite und in den Einstellungen, egal von wo aus das Update gestartet wurde.
        UpdateBanner.Visibility = Visibility.Visible;
        UpdateNowButton.Visibility = Visibility.Collapsed;
        UpdateProgress.Visibility = SetUpdateProgress.Visibility = Visibility.Visible;
        UpdateProgress.Value = SetUpdateProgress.Value = 0;
        UpdateCheckButton.IsEnabled = false;
        try
        {
            var progress = new Progress<(string Stage, int Percent)>(p =>
            {
                UpdateText.Text = UpdateState.Text = p.Stage;
                UpdateProgress.Value = SetUpdateProgress.Value = p.Percent;
            });
            var staging = await UpdateInstaller.PrepareAsync(_update, progress, CancellationToken.None);
            UpdateText.Text = UpdateState.Text = Loc.T("upd_restart");
            AddLog(Loc.T("upd_restart"));
            UpdateInstaller.StartApply(staging);   // neue Version tauscht die Dateien aus, sobald diese beendet ist
            _exiting = true;
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            Services.Log.Write("update: " + ex);
            _installing = false;
            UpdateProgress.Visibility = SetUpdateProgress.Visibility = Visibility.Collapsed;
            UpdateNowButton.IsEnabled = SideUpdateButton.IsEnabled = UpdateCheckButton.IsEnabled = true;
            UpdateState.Text = Loc.T("upd_err", ex.Message);
            PlayButton.IsEnabled = HasGame && !_busy;
            ShowUpdate();
            Dlg.Show(this, Loc.T("upd_err", ex.Message), Loc.T("upd_prompt_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void UpdateOpen_Click(object sender, RoutedEventArgs e)
    {
        if (_update != null) OpenUrl(_update.Url);
    }

    private async void UpdateCheck_Click(object sender, RoutedEventArgs e) => await CheckUpdatesAsync(true);

    private void ChatOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        _u.ChatFlash = ChatFlashBox.IsChecked == true;
        _u.ChatWorldHint = ChatWorldBox.IsChecked == true;
        var store = ChatStoreBox.IsChecked == true;
        if (!store && _u.ChatStore) { ChatHistory.Clear(); ChatStoreState.Text = Loc.T("chat_cleared"); }
        else if (store && !_u.ChatStore && _social != null && _social.Key != "") ChatHistory.Save(_social.Key, _chat);
        _u.ChatStore = store;
        var sol = SolStatusBox.IsChecked == true;
        if (!sol && _u.SolitaireStatus) _ = SendSolPresenceAsync(false);
        _u.SolitaireStatus = sol;
        _u.ShowAway = AwayBox.IsChecked == true;
        if (!_u.ShowAway && _awayOn) _ = UpdateAwayAsync();
        var community = CommunityBox.IsChecked == true;
        if (community != _u.CommunityOnline)
        {
            _u.CommunityOnline = community;
            ReportService.CommunityOff = !community;
            AddLog(Loc.T(community ? "set_community_on" : "set_community_off"));
            ApplyStreamsEnabled();
            ApplyRoadmapEnabled();
            RenderCards();
            RenderHours();
        }
        SettingsService.Save(_u);
        UpdateFriendsBadge();
        RenderChannels();
    }

    private void ChatClear_Click(object sender, RoutedEventArgs e)
    {
        if (Dlg.Show(this, Loc.T("chat_clear_q"), Loc.T("set_chat_h"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        ChatHistory.Clear();
        _chat.RemoveAll(l => l.Channel == "whisper");
        _unread.Clear();
        if (_channel != "") _channel = "";
        RenderAllSocial();
        ChatStoreState.Text = Loc.T("chat_cleared");
    }

    private void UpdateBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        _u.CheckUpdates = UpdateBox.IsChecked == true;
        SettingsService.Save(_u);
    }

    // ---------- Neuigkeiten ----------
    private async Task LoadNewsAsync()
    {
        try
        {
            (_news, _newsSource, _newsStamp) = await NewsService.LoadAsync(_cfg.NewsUrl);
        }
        catch (Exception ex) { Services.Log.Write("news: " + ex.Message); }
        RenderNews();
        await LoadNewsImagesAsync();
    }

    /// <summary>Titelbilder nach dem Text nachladen (nacheinander, höchstens 20), dann neu anzeigen.</summary>
    private async Task LoadNewsImagesAsync()
    {
        if (_imagesLoading) return;
        _imagesLoading = true;
        try
        {
            var missing = _news.Select(n => n.Image).Where(i => i != "" && !_newsImages.ContainsKey(i)).Distinct().Take(20).ToList();
            if (missing.Count == 0) return;
            foreach (var src in missing) _newsImages[src] = await NewsService.LoadImageAsync(src);
            RenderNews();
            await Task.Run(NewsService.CleanImageCache);
        }
        finally { _imagesLoading = false; }
    }

    private ImageSource? CoverOf(NewsEntry n) => n.Image != "" && _newsImages.TryGetValue(n.Image, out var img) ? img : null;

    private static Brush NewsBrush(string type) => type switch
    {
        "event" => Frozen(0xFF, 0x99, 0x00),
        "patch" => Frozen(0x7F, 0xD6, 0xA0),
        "maintenance" => Frozen(0xE0, 0x7F, 0x7F),
        _ => Frozen(0x8F, 0xB8, 0xE8)
    };

    private const int NewsPerPage = 6;
    private int _newsPage;

    private void RenderNewsPager(int pages)
    {
        NewsPager.Children.Clear();
        NewsPager.Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (pages <= 1) return;
        Button B(string text, int target, bool icon, bool on = false)
        {
            var b = new Button
            {
                Content = icon ? new TextBlock { Text = text, Style = (Style)FindResource("Icon"), FontSize = 12, Margin = new Thickness(0) } : text,
                MinWidth = 38, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(3, 0, 3, 0), FontSize = 14, FontWeight = FontWeights.Bold,
                IsEnabled = target >= 0 && target < pages && target != _newsPage || on,
            };
            if (on) b.Style = (Style)FindResource("PrimaryButton");
            b.Click += (_, _) => { if (target == _newsPage) return; _newsPage = target; RenderNews(); NewsPage.ScrollToTop(); };
            return b;
        }
        var prev = B(FlowDirection == FlowDirection.RightToLeft ? "\uf054" : "\uf053", _newsPage - 1, true);
        System.Windows.Automation.AutomationProperties.SetName(prev, Loc.T("news_prev"));
        NewsPager.Children.Add(prev);
        for (int i = 0; i < pages; i++)
        {
            var b = B((i + 1).ToString(UiCulture), i, false, i == _newsPage);
            System.Windows.Automation.AutomationProperties.SetName(b, Loc.T("news_page", i + 1, pages));
            NewsPager.Children.Add(b);
        }
        var next = B(FlowDirection == FlowDirection.RightToLeft ? "\uf053" : "\uf054", _newsPage + 1, true);
        System.Windows.Automation.AutomationProperties.SetName(next, Loc.T("news_next"));
        NewsPager.Children.Add(next);
    }

    private void RenderNews()
    {
        var all = _news.Select(n => new NewsVm(
            n.TitleText, n.BodyText, n.BodyText == "" ? Visibility.Collapsed : Visibility.Visible,
            Loc.T("news_type_" + n.Type), NewsBrush(n.Type),
            Dates.Day(n.Date) + (n.Until is { } u ? " · " + Loc.T("news_until", Dates.Day(u)) : "")
                + (n.Start is { } st ? " · " + Loc.T("news_starts", EventTime(st)) : ""),
            n.Pinned ? Visibility.Visible : Visibility.Collapsed, Loc.T("news_pinned"),
            Loc.T("news_more"), n.Link, n.Link == "" ? Visibility.Collapsed : Visibility.Visible,
            CoverOf(n), CoverOf(n) != null ? Visibility.Visible : Visibility.Collapsed,
            n.Id, Dates.Day(n.Date), Excerpt(n.BodyText), Loc.T("news_read"))).ToList();
        // Blättern: 6 Kacheln pro Seite
        var pages = Math.Max(1, (all.Count + NewsPerPage - 1) / NewsPerPage);
        _newsPage = Math.Clamp(_newsPage, 0, pages - 1);
        NewsList.ItemsSource = all.Skip(_newsPage * NewsPerPage).Take(NewsPerPage).ToList();
        RenderNewsPager(pages);
        if (_openArticle != null) ShowArticle(_openArticle, scroll: false); // Ansicht aktualisieren, Leseposition behalten
        NewsEmpty.Visibility = _news.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NewsSourceText.Text = _newsSource switch
        {
            NewsSource.Online => Loc.T("news_src_online", Dates.Stamp(_newsStamp)),
            NewsSource.Cache => Loc.T("news_src_cache", Dates.Stamp(_newsStamp)),
            _ => NewsService.Configured(_cfg.NewsUrl) ? Loc.T("news_src_cache", "–") : Loc.T("news_src_local")
        };

        var unseen = _news.Where(n => !_u.SeenNews.Contains(n.Id)).ToList();
        NewsBadge.Visibility = unseen.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NewsBadgeText.Text = unseen.Count > 9 ? "9+" : unseen.Count.ToString();

        // Hinweis auf der Spielen-Seite: neuester ungelesener Eintrag, sonst eine laufende Wartung
        var top = unseen.FirstOrDefault() ?? _news.FirstOrDefault(n => n.Type == "maintenance");
        _newsTopId = top?.Id;   // ob die Zeile erscheint, entscheidet RenderEvent (keine Doppelung)
        if (top != null)
        {
            NewsBannerType.Text = Loc.T("news_type_" + top.Type);
            NewsBannerChip.Background = NewsBrush(top.Type);
            NewsBannerText.Text = top.TitleText;
            NewsBannerText.Tag = top.Id;
            var thumb = CoverOf(top);
            NewsBannerImage.Source = thumb;
            NewsBannerThumb.Visibility = thumb != null ? Visibility.Visible : Visibility.Collapsed;
        }
        RenderEvent();
    }

    /// <summary>Anrisstext für die Kachel: erster Absatz, höchstens 160 Zeichen.</summary>
    private static string Excerpt(string body)
    {
        var first = body.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l != "") ?? "";
        return first.Length > 160 ? first[..157].TrimEnd() + "…" : first;
    }

    private string? _openArticle;

    private void NewsTile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: NewsVm vm }) ShowArticle(vm.Id);
    }

    private void ShowArticle(string id, bool scroll = true)
    {
        var vm = (NewsList.ItemsSource as IEnumerable<NewsVm>)?.FirstOrDefault(v => v.Id == id);
        if (vm == null) { NewsBack_Click(this, new RoutedEventArgs()); return; }
        _openArticle = id;
        ArticleAccent.Background = vm.Accent;
        ArticleChip.Background = vm.Accent;
        ArticleType.Text = vm.TypeLabel;
        ArticleDate.Text = vm.DateLabel;
        ArticleTitle.Text = vm.Title;
        SetArticleBody(vm.Body);
        ArticleBody.Visibility = vm.BodyVisibility;
        ArticleCover.Source = vm.Cover;
        ArticleCoverBox.Visibility = vm.CoverVisibility;
        ArticleLink.Content = vm.MoreLabel.ToUpper(UiCulture);
        ArticleLink.Tag = vm.Link;
        ArticleLink.Visibility = vm.LinkVisibility;
        if (NewsArticle.Visibility != Visibility.Visible) FadeIn(NewsArticle);
        NewsOverview.Visibility = Visibility.Collapsed;
        NewsArticle.Visibility = Visibility.Visible;
        if (scroll) NewsPage.ScrollToTop();
    }

    /// <summary>Artikeltext. Zwischenüberschrift: kurze Zeile ohne „•“, direkt gefolgt von einer Aufzählungszeile.</summary>
    private void SetArticleBody(string body)
    {
        ArticleBody.FontSize = 16;
        ArticleBody.LineHeight = 25;
        ArticleBody.Foreground = Frozen(0xD5, 0xDA, 0xE1);
        ArticleBody.Inlines.Clear();
        var lines = body.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0) ArticleBody.Inlines.Add(new System.Windows.Documents.LineBreak());
            var run = new System.Windows.Documents.Run(lines[i]);
            var line = lines[i].Trim();
            if (line.Length is > 0 and <= 60 && !line.StartsWith('•') && i + 1 < lines.Length && lines[i + 1].TrimStart().StartsWith('•'))
            {
                run.FontWeight = FontWeights.Bold;
                run.Foreground = Brushes.White;
            }
            ArticleBody.Inlines.Add(run);
        }
    }

    private void NewsBack_Click(object sender, RoutedEventArgs e)
    {
        _openArticle = null;
        NewsArticle.Visibility = Visibility.Collapsed;
        if (NewsOverview.Visibility != Visibility.Visible) FadeIn(NewsOverview);
        NewsOverview.Visibility = Visibility.Visible;
    }

    private void NewsNav_Click(object sender, RoutedEventArgs e)
    {
        // Klick auf die Hinweisleiste öffnet direkt den Beitrag, die Navigation die Übersicht
        var fromBanner = sender == NewsBannerOpen;
        var top = NewsBannerText.Tag as string;
        ShowPage("news");
        if (fromBanner && top != null) ShowArticle(top); else NewsBack_Click(this, e);
        // Alles Angezeigte gilt als gelesen; die Liste bleibt klein (nur aktuelle IDs).
        var ids = _news.Select(n => n.Id).ToList();
        if (ids.Any(id => !_u.SeenNews.Contains(id)))
        {
            _u.SeenNews = _u.SeenNews.Where(ids.Contains).Concat(ids).Distinct().Take(200).ToList();
            SettingsService.Save(_u);
        }
        RenderNews();
    }

    private async void NewsRefresh_Click(object sender, RoutedEventArgs e)
    {
        NewsRefreshButton.IsEnabled = false;
        try { await LoadNewsAsync(); } finally { NewsRefreshButton.IsEnabled = true; }
    }

    private void NewsLink_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string link }) OpenUrl(link);
    }

    // ---------- Einstellungen ----------
    private void LoadSettingsPage()
    {
        RenderSettingsTabs();
        ShowSteamState();
        _updating = true;
        try
        {
            FolderBox.Text = _s.Client;
            FirewallBox.IsChecked = _s.Firewall == true;
            FileCheckBox.IsChecked = !_u.SkipFileCheck;
            UpdateBox.IsChecked = _u.CheckUpdates;
            ChatFlashBox.IsChecked = _u.ChatFlash;
            ChatWorldBox.IsChecked = _u.ChatWorldHint;
            ChatStoreBox.IsChecked = _u.ChatStore;
            SolStatusBox.IsChecked = _u.SolitaireStatus;
            AwayBox.IsChecked = _u.ShowAway;
            CommunityBox.IsChecked = _u.CommunityOnline;
            LoadNotifySettings();
            UpdateState.Text = UpdateService.Configured(_cfg.UpdateRepo) ? Loc.T("upd_current", UpdateService.Current.ToString(3)) : Loc.T("upd_off");

            LangPanel.Children.Clear();
            foreach (var (code, name) in Loc.Languages)
            {
                var chip = new RadioButton { Content = name, Tag = code, GroupName = "lang", Style = (Style)FindResource("LangChip"), IsChecked = Loc.Lang == code };
                Ui.SetKeepCase(chip, true);
                chip.Checked += Lang_Checked;
                LangPanel.Children.Add(chip);
            }
        }
        finally { _updating = false; }
        GameFiles.ChooseFolder(_gameBase, Dx12Box.IsChecked == true, out var problem);
        FolderNote.Text = problem != "" ? problem : Loc.T("folder_ok");
        _ = UpdateRepairButtonAsync();
    }

    /// <summary>„In Steam reparieren“ immer zeigen, wenn der Spielordner eine Steam-Installation ist.</summary>
    private async Task UpdateRepairButtonAsync()
    {
        RepairPanel.Visibility = Visibility.Collapsed;
        var gameBase = _gameBase;
        if (gameBase == "") return;
        var appId = _cfg.SteamAppId;
        var steam = await Task.Run(() =>
        {
            try { return PlayService.IsSteamInstall(gameBase, appId); }
            catch (Exception ex) { Services.Log.Write("steam repair check: " + ex.Message); return false; }
        });
        // Inzwischen anderer Ordner gewählt: das Ergebnis gilt nicht mehr
        if (gameBase != _gameBase) return;
        RepairPanel.Visibility = steam ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RepairSteam_Click(object sender, RoutedEventArgs e)
    {
        if (UiTestMode.Active) { UiTestMode.Log("STEAM REPAIR blocked (no external start in UI test mode)"); return; }
        if (_gameBase == "") return;
        // Beide Fassungen prüfen (DX11 im Spielordner, DX12 in XVersion): Steam darf keine Dateien ersetzen, solange das Spiel läuft
        if (_busy || _gameRunning || VoiceService.GameRunning(_gameBase) || VoiceService.GameRunning(Path.Combine(_gameBase, "XVersion")))
        {
            Dlg.Show(this, Loc.T("play_running"), Loc.T("btn_repair_steam"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        PlayService.StartSteamValidate(_cfg.SteamAppId, text =>
        {
            AddLog(text);
            Dlg.Show(this, text, Loc.T("btn_repair_steam"), MessageBoxButton.OK, MessageBoxImage.Information);
        });
    }

    private void Lang_Checked(object sender, RoutedEventArgs e)
    {
        if (_updating || sender is not RadioButton { Tag: string code } || code == Loc.Lang) return;
        _u.Language = code;
        SettingsService.Save(_u);
        Loc.Set(code);
    }

    private async void ChangeFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Loc.T("dlg_folder_title") };
        if (dlg.ShowDialog(this) != true) return;
        var root = GameValidator.FindClientRoot(dlg.FolderName);
        if (root == null) { Dlg.Show(this, Loc.T("dlg_noexe"), Loc.T("dlg_invalid_folder"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        try
        {
            await Task.Run(() => GameFiles.ValidateClient(root));
            ChangeSettings(s => s.Client = root);
            _u.SetupDone = true; SettingsService.Save(_u);
            RefreshAll();
            LoadSettingsPage();
        }
        catch (Exception ex) { Dlg.Show(this, ex.Message, Loc.T("dlg_gamefolder"), MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void Firewall_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        var on = FirewallBox.IsChecked == true;
        ChangeSettings(s => s.Firewall = on);
        if (on && _s.Client != "")
        {
            var fwBase = GameFiles.SplitFolder(_s.Client).Base;
            foreach (var f in new[] { fwBase, System.IO.Path.Combine(fwBase, "XVersion") }) FirewallState.ClearFailed(f);
        }
    }

    private void FileCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        _u.SkipFileCheck = FileCheckBox.IsChecked != true;
        SettingsService.Save(_u);
    }

    private async void FirewallStatus_Click(object sender, RoutedEventArgs e)
    {
        try { Dlg.Show(this, await FirewallService.StatusAsync(_s.Client), Loc.T("dlg_fw_status"), MessageBoxButton.OK, MessageBoxImage.Information); }
        catch (Exception ex) { Dlg.Show(this, ex.Message, Loc.T("dlg_fw_status"), MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async void FirewallReset_Click(object sender, RoutedEventArgs e)
    {
        if (Dlg.Show(this, Loc.T("dlg_fw_reset_ask"), Loc.T("dlg_fw_reset_title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            await FirewallService.ResetAllAsync();
            Dlg.Show(this, Loc.T("dlg_fw_reset_done"), Loc.T("dlg_firewall"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { Dlg.Show(this, ex.Message, Loc.T("dlg_firewall"), MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Title = Loc.T("dlg_export_title"), FileName = "roe-join-accounts.json", Filter = Loc.T("file_json") };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var (servers, accounts) = BackupService.Export(RoeSettings.Load(), dlg.FileName);
            Dlg.Show(this, Loc.T("dlg_export_done", accounts, servers), Loc.T("dlg_backup"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { Dlg.Show(this, ex.Message, Loc.T("dlg_backup"), MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = Loc.T("dlg_import_title"), Filter = Loc.T("file_json_all"), CheckFileExists = true };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var (added, updated, skipped) = await BackupService.ImportAsync(RoeSettings.Load(), dlg.FileName, new WpfPrompt(this));
            _s = RoeSettings.Load();
            RefreshAll();
            Dlg.Show(this, Loc.T("dlg_import_done", added, updated) + (skipped.Count > 0 ? Loc.T("dlg_import_skipped", string.Join(", ", skipped)) : ""),
                Loc.T("dlg_backup"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { Dlg.Show(this, ex.Message, Loc.T("dlg_backup"), MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.ConfigDir);

    internal static void OpenFolder(string path)
    {
        try { Directory.CreateDirectory(path); Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Services.Log.Write("open folder: " + ex.Message); }
    }

    /// <summary>Standard 1440 × 900; auf kleineren Bildschirmen so groß, wie der Arbeitsbereich erlaubt.</summary>
    private void FitToScreen()
    {
        var wa = SystemParameters.WorkArea;
        Width = Math.Max(1100, Math.Min(Width, wa.Width - 24));
        Height = Math.Min(Math.Max(700, Math.Min(Height, wa.Height - 24)), wa.Height);
        // Mitte des Arbeitsbereichs (nicht des ganzen Bildschirms), Fenster ganz darin halten
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Math.Max(wa.Left, Math.Min(wa.Left + (wa.Width - Width) / 2, wa.Right - Width));
        Top = Math.Max(wa.Top, Math.Min(wa.Top + (wa.Height - Height) / 2, wa.Bottom - Height));
    }
}
