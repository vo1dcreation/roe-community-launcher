using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Eigene Turniere auf der Spielen-Seite: Für welches Turnier das gewählte Konto angemeldet ist, ob der Check-in offen ist,
/// Einchecken mit einem Klick (jedes Teammitglied darf, der Server entscheidet), Turnierseite eingeloggt öffnen, Kalender.
/// Abfrage im Takt, den der Server vorgibt (next_poll: 5 min, bei offenem Check-in 1 min); im Spiel nicht, dort erinnert
/// der Server selbst. Hinweise: einmal, wenn der Check-in aufgeht, und einmal 10 Minuten vor Schluss, falls noch keiner
/// eingecheckt hat. Hat ein Teammitglied eingecheckt, verschwindet der Hinweis von selbst.
/// Dazu die Seite „Turniere“ mit allen angekündigten Turnieren (öffentliche Liste, scope=listed) und, wer für nichts
/// angemeldet ist, auf der Spielen-Seite das nächste Turnier mit offener Anmeldung. Anmelden und Teams bleiben auf der
/// Turnierseite des Servers (der Launcher öffnet sie eingeloggt); nachgebaut wird davon nichts.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _tourTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly DispatcherTimer _tourTick = new() { Interval = TimeSpan.FromSeconds(30) };
    private List<TournamentService.Signup> _tours = new();
    private List<TournamentService.Listed> _listed = new();
    private DateTime _listedAt = DateTime.MinValue;
    private List<TournamentService.Listed> _recent = new();
    private DateTime _recentAt = DateTime.MinValue;
    private string? _recentHost;
    private bool _tourBusy;
    private bool _tourRerun, _tourRerunList, _tourRerunForce;
    private bool _tourCheckingIn;
    private string _tourKey = "";
    private string _tourBannerName = "";

    private bool SameAsTourBanner(string title) =>
        _tourBannerName != "" && title != "" &&
        (title.Contains(_tourBannerName, StringComparison.OrdinalIgnoreCase) || _tourBannerName.Contains(title, StringComparison.OrdinalIgnoreCase));

    /// <summary>Name in der Turnierleiste merken und die Event-Leiste neu prüfen (kein doppelter Countdown).</summary>
    private void SetTourBannerName(string name)
    {
        if (name == _tourBannerName) return;
        _tourBannerName = name;
        RenderEvent();
    }

    private void InitTournaments()
    {
        _tourTimer.Tick += async (_, _) => await RefreshTournamentsAsync();
        _tourTick.Tick += (_, _) => { if (_tours.Count > 0 || _listed.Count > 0) RenderTournaments(); if (_page == "tournaments" && IsVisible) RenderTournamentsPage(); };
        _tourTimer.Start();
        _tourTick.Start();
        OnReady(async () => { await Task.Delay(TimeSpan.FromSeconds(6)); await RefreshTournamentsAsync(); });
    }

    private (string Host, string Token)? TourAccount()
    {
        var host = TournamentService.Host(SelectedServer?.Address);
        var token = SelectedAccount?.Account?.Token ?? "";
        return host != null && token.Length == 64 ? (host, token) : null;
    }

    private string? TourHost => TournamentService.Host(SelectedServer?.Address);

    private async Task RefreshTournamentsAsync(bool forceList = false, bool force = false)
    {
        if (_gameRunning && !force) return;   // force: einmal nach dem Check-in, auch im Spiel
        var host = TourHost;
        var acc = TourAccount();
        var key = (host ?? "") + "|" + (acc is { } a ? a.Token[..8] : "");
        if (key != _tourKey)
        {
            _tours.Clear(); _listed.Clear(); _listedAt = DateTime.MinValue; _tourKey = key;
            if (host != _recentHost) { _recent.Clear(); _recentHost = host; }
            _recentAt = DateTime.MinValue;
            RenderTournaments();
            if (_page == "tournaments") _ = RefreshRecentAsync();
        }
        if (_tourBusy) { _tourRerun = true; _tourRerunList |= forceList; _tourRerunForce |= force; return; }   // läuft noch (evtl. altes Konto): danach neu
        if (host == null) return;
        _tourBusy = true;
        try
        {
            // Öffentliche Liste: höchstens alle 5 Minuten (auf der Turnierseite bei jedem Öffnen)
            if (forceList || DateTime.UtcNow - _listedAt > TimeSpan.FromMinutes(5))
            {
                var l = await TournamentService.ListedAsync(host);
                if (key != _tourKey) return;
                if (l != null) { _listed = l; _listedAt = DateTime.UtcNow; }
            }
            if (acc is { } ta)
            {
                var r = await TournamentService.CheckinsAsync(ta.Host, ta.Token);
                if (key != _tourKey) return;   // inzwischen anderes Konto
                if (r == null) { _tours.Clear(); _tourTimer.Interval = TimeSpan.FromMinutes(5); }
                else
                {
                    _tours = r.Signups.Where(s => s.EntryState is "in" or "waiting" && s.State != "finished").OrderBy(s => s.Start).ToList();
                    _tourTimer.Interval = TimeSpan.FromSeconds(r.NextPoll);
                }
            }
            else { _tours.Clear(); _tourTimer.Interval = TimeSpan.FromMinutes(5); }
            RenderTournaments();
            if (!_gameRunning) NotifyTournaments();   // im Spiel erinnert der Server selbst
        }
        catch (Exception ex) { Log.Write("tournaments: " + ex.Message); }
        finally
        {
            _tourBusy = false;
            if (_tourRerun) { var fl = _tourRerunList; var fo = _tourRerunForce; _tourRerun = false; _tourRerunList = false; _tourRerunForce = false; _ = RefreshTournamentsAsync(fl, fo); }
        }
        if (_page == "tournaments") RenderTournamentsPage();
    }

    private async Task LoadTournamentsPageAsync()
    {
        RenderTournamentsPage();
        var upcoming = RefreshTournamentsAsync(true);   // setzt zuerst _tourKey, dann läuft beides nebeneinander
        await Task.WhenAll(upcoming, RefreshRecentAsync());
    }

    private async void TrRefresh_Click(object sender, RoutedEventArgs e)
    {
        var upcoming = RefreshTournamentsAsync(true);
        await Task.WhenAll(upcoming, RefreshRecentAsync(force: true));
    }

    /// <summary>Beendete Turniere, nur für die Seite „Turniere“: höchstens alle 60 s, außer über den Aktualisieren-Knopf.</summary>
    private async Task RefreshRecentAsync(bool force = false)
    {
        if (_gameRunning || TourHost is not { } host) return;
        if (!force && DateTime.UtcNow - _recentAt < TimeSpan.FromSeconds(60)) return;
        _recentAt = DateTime.UtcNow;
        var key = _tourKey;
        var l = await TournamentService.FinishedAsync(host);
        if (key != _tourKey || host != TourHost) return;
        if (l == null) { _recentAt = DateTime.MinValue; return; }   // Fehler: beim nächsten Öffnen gleich wieder versuchen
        _recent = l;
        if (_page == "tournaments") RenderTournamentsPage();
    }

    private string IcsFor(long id) => _listed.FirstOrDefault(l => l.Id == id)?.IcsUrl ?? "";

    private void RenderTournaments()
    {
        if (!IsInitialized) return;
        var t = _tours.FirstOrDefault();
        if (t == null) { RenderNextTournamentBanner(); return; }
        TourBanner.Visibility = Visibility.Visible;
        SetTourBannerName(t.Name);
        var now = DateTimeOffset.UtcNow;
        var running = t.State == "running" || (t.Start <= now && t.Start != DateTimeOffset.MinValue);

        // Zustand → Chip, Farbe, Zeile
        string chip, line;
        Brush chipBrush = (Brush)FindResource("OrangeBrush");
        var needsCheckIn = t.Open && !t.CheckedIn;
        if (running) { chip = Loc.T("tc_chip_live"); chipBrush = OkBrush; line = Loc.T("tc_st_running"); }
        else if (t.CheckedIn) { chip = Loc.T("tc_chip_done"); chipBrush = OkBrush; line = Loc.T("tc_st_done"); }
        else if (needsCheckIn) { chip = Loc.T("tc_chip_checkin"); line = Loc.T("tc_st_open", EventTime(t.Closes!.Value), Countdown(t.Closes!.Value - now)); }
        else
        {
            chip = Loc.T(t.EntryState == "waiting" ? "tc_chip_waiting" : "tc_chip_signed");
            line = t.Reason switch
            {
                "not_open" when t.Opens != null => Loc.T("tc_st_not_open", EventTime(t.Opens.Value)),
                "closed" => Loc.T("tc_st_closed"),
                "entry_out" => Loc.T("tc_st_out"),
                _ => ""
            };
        }

        var dock = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(buttons, Dock.Right);
        if (needsCheckIn && t.CanCheckIn && !running)
        {
            var b = new Button { Content = Loc.T("tc_checkin"), Style = (Style)FindResource("PrimaryButton"), Padding = new Thickness(16, 7, 16, 7), FontSize = 11, Margin = new Thickness(12, 0, 0, 0), IsEnabled = !_tourCheckingIn };
            b.Click += async (_, _) => { b.IsEnabled = false; await CheckInAsync(t); };
            buttons.Children.Add(b);
        }
        var page = new Button { Content = Loc.T("tc_page"), Padding = new Thickness(14, 6, 14, 6), FontSize = 11, Margin = new Thickness(8, 0, 0, 0) };
        page.Click += async (_, _) => await OpenTournamentPageAsync(t.TournamentId, t.PageUrl);
        buttons.Children.Add(page);
        if (IcsFor(t.TournamentId) is { Length: > 0 } ics && !running) buttons.Children.Add(CalendarButton(ics));
        dock.Children.Add(buttons);

        if (!running && !needsCheckIn && t.Start > now)
        {
            var cd = new TextBlock { Text = Countdown(t.Start - now), FontSize = 20, FontWeight = FontWeights.Black, Foreground = (Brush)FindResource("OrangeBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(cd, Dock.Right);
            dock.Children.Add(cd);
        }

        var chipEl = new Border { Style = (Style)FindResource("Chip"), Background = chipBrush, VerticalAlignment = VerticalAlignment.Center,
                                  Child = new TextBlock { Text = chip, FontSize = 10, FontWeight = FontWeights.Black, Foreground = (Brush)FindResource("InkBrush") } };
        DockPanel.SetDock(chipEl, Dock.Left);
        dock.Children.Add(chipEl);

        var role = t.Role switch { "captain" => Loc.T("tc_role_captain"), "co_captain" => Loc.T("tc_role_co_captain"), "member" => Loc.T("tc_role_member"), _ => "" };
        var who = string.Join(" · ", new[] { t.EntryName != "" ? Loc.T("tc_team", t.EntryName) : "", role }.Where(x => x != ""));
        var title = t.Name + (who != "" ? "  ·  " + who : "") + (_tours.Count > 1 ? "  " + Loc.T("tc_more", _tours.Count - 1) : "");
        var sub = string.Join("  ·  ", new[] { line, running ? "" : Loc.T("tc_start", EventTime(t.Start)) }.Where(x => x != ""));
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        texts.Children.Add(new TextBlock { Text = sub, FontSize = 11, Foreground = needsCheckIn ? (Brush)FindResource("OrangeBrush") : (Brush)FindResource("MutedBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
        dock.Children.Add(texts);

        TourBanner.BorderBrush = needsCheckIn ? (Brush)FindResource("OrangeBrush") : (Brush)FindResource("LineBrush");
        TourBanner.Child = dock;
    }

    /// <summary>Hinweise: Check-in offen (einmal) und 10 Minuten vor Schluss (einmal), nur solange keiner eingecheckt hat.</summary>
    private void NotifyTournaments()
    {
        var now = DateTimeOffset.UtcNow;
        var changed = false;
        foreach (var t in _tours.Where(t => t.Open && !t.CheckedIn && t.Closes != null))
        {
            var left = t.Closes!.Value - now;
            string? key = null, text = null;
            if (left <= TimeSpan.FromMinutes(10) && !_u.TourNotified.Contains("late:" + t.EntryId))
            {
                key = "late:" + t.EntryId; text = Loc.T("tc_nt_late", Math.Max(1, (int)Math.Ceiling(left.TotalMinutes)), t.Name);
                if (!_u.TourNotified.Contains("open:" + t.EntryId)) _u.TourNotified.Add("open:" + t.EntryId);
            }
            else if (!_u.TourNotified.Contains("open:" + t.EntryId))
            { key = "open:" + t.EntryId; text = Loc.T("tc_nt_open", t.Name, EventTime(t.Closes.Value)); }
            if (key == null) continue;
            _u.TourNotified.Add(key);
            changed = true;
            AddLog(text!);
            Toast.Show(Loc.T("tc_nt_title"), text!, "★", () => { BringToFront(); ShowPage("play"); }, null, (Brush)FindResource("OrangeBrush"));
            if (Away || !IsActive) TaskbarFlash.Start(this);
        }
        if (changed)
        {
            while (_u.TourNotified.Count > 40) _u.TourNotified.RemoveAt(0);
            SettingsService.Save(_u);
        }
    }

    private async Task CheckInAsync(TournamentService.Signup t)
    {
        if (_tourCheckingIn || TourAccount() is not { } a) return;
        _tourCheckingIn = true;   // die Knöpfe werden alle 30 s neu gebaut und bleiben bis zur Antwort gesperrt
        try
        {
            var (ok, error) = await TournamentService.CheckInAsync(a.Host, a.Token, t.EntryId);
            if (ok) AddLog(Loc.T("tc_done_ok", t.Name));
            else Dlg.Show(this, Loc.T(error switch { "closed" => "tc_err_closed", "out" => "tc_st_out", "denied" => "tc_err_denied", _ => "tc_err" }),
                          Loc.T("tc_nt_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            for (var i = 0; _tourBusy && i < 50; i++) await Task.Delay(200);   // laufende Abfrage kennt den Check-in noch nicht
            await RefreshTournamentsAsync(force: true);
        }
        finally
        {
            _tourCheckingIn = false;
            RenderTournaments();
            if (_page == "tournaments") RenderTournamentsPage();
        }
    }

    /// <summary>Turnierseite eingeloggt öffnen (Einmal-Link, 60 s), dort meldet man sich an. Ohne Konto: die öffentliche Seite.</summary>
    private async Task OpenTournamentPageAsync(long tournamentId, string publicUrl)
    {
        string? url = null;
        if (TourAccount() is { } a)
        {
            if (Dlg.Show(this, Loc.T("tour_confirm", $"https://{a.Host}"), Loc.T("nav_tournaments"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { url = await TournamentService.LoginLinkAsync(a.Host, a.Token, tournamentId); }
            catch (Exception ex) { Log.Write("login link: " + ex.Message); }
        }
        url ??= publicUrl != "" ? publicUrl : null;
        if (url == null) return;
        ActivityLog.Net($"browser: {new Uri(url).Host} (tournament{(url.Contains("ticket=", StringComparison.Ordinal) ? ", one-time login" : "")})");
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private Button CalendarButton(string ics)
    {
        var cal = new Button { Padding = new Thickness(10, 6, 10, 6), FontSize = 11, Margin = new Thickness(8, 0, 0, 0), ToolTip = Loc.T("tc_calendar_tip"),
                               Content = new TextBlock { Text = "\uf073", Style = (Style)FindResource("Icon"), FontSize = 12, Margin = new Thickness(0) } };
        System.Windows.Automation.AutomationProperties.SetName(cal, Loc.T("tc_calendar_tip"));
        cal.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(ics) { UseShellExecute = true }); } catch { } };
        return cal;
    }

    /// <summary>Für nichts angemeldet: das nächste Turnier mit offener Anmeldung auf der Spielen-Seite.</summary>
    private void RenderNextTournamentBanner()
    {
        var now = DateTimeOffset.UtcNow;
        var n = _listed.FirstOrDefault(l => l.SignupOpen && l.Start > now);
        TourBanner.Visibility = n != null ? Visibility.Visible : Visibility.Collapsed;
        SetTourBannerName(n?.Name ?? "");
        if (n == null) { TourBanner.Child = null; return; }
        var dock = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(buttons, Dock.Right);
        var signup = new Button { Content = Loc.T("tc_signup"), Padding = new Thickness(14, 6, 14, 6), FontSize = 11, Margin = new Thickness(12, 0, 0, 0) };
        signup.Click += async (_, _) => await OpenTournamentPageAsync(n.Id, n.PageUrl);
        buttons.Children.Add(signup);
        var all = new Button { Content = Loc.T("tc_all"), Padding = new Thickness(14, 6, 14, 6), FontSize = 11, Margin = new Thickness(8, 0, 0, 0) };
        all.Click += (_, _) => ShowPage("tournaments");
        buttons.Children.Add(all);
        dock.Children.Add(buttons);
        var cd = new TextBlock { Text = Countdown(n.Start - now), FontSize = 20, FontWeight = FontWeights.Black, Foreground = (Brush)FindResource("OrangeBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        DockPanel.SetDock(cd, Dock.Right);
        dock.Children.Add(cd);
        var chipEl = new Border { Style = (Style)FindResource("Chip"), Background = (Brush)FindResource("OrangeBrush"), VerticalAlignment = VerticalAlignment.Center,
                                  Child = new TextBlock { Text = Loc.T("tc_chip_signed"), FontSize = 10, FontWeight = FontWeights.Black, Foreground = (Brush)FindResource("InkBrush") } };
        DockPanel.SetDock(chipEl, Dock.Left);
        dock.Children.Add(chipEl);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = n.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        texts.Children.Add(new TextBlock { Text = string.Join("  ·  ", new[] { Loc.T("tc_start", EventTime(n.Start)), FormatText(n.TeamSize, n.Matches), EntriesText(n) }.Where(x => x != "")),
                                           FontSize = 11, Foreground = (Brush)FindResource("MutedBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
        dock.Children.Add(texts);
        TourBanner.BorderBrush = (Brush)FindResource("LineBrush");
        TourBanner.Child = dock;
    }

    private static string FormatText(int teamSize, int matches) => string.Join(", ", new[]
    {
        teamSize is >= 1 and <= 4 ? Loc.T("tc_size_" + teamSize) : "",
        matches > 0 ? Loc.T("tc_matches", matches) : ""
    }.Where(x => x != ""));

    private static string EntriesText(TournamentService.Listed l) =>
        l.MaxEntries > 0 ? Loc.T("tc_entries", l.Entries, l.MaxEntries) : l.Entries > 0 ? Loc.T("tc_entries_open", l.Entries) : "";

    // ---------- Seite „Turniere“ ----------

    private void RenderTournamentsPage()
    {
        if (!IsInitialized) return;
        TrHost.Children.Clear();
        if (TourHost == null) { TrHost.Children.Add(TrMuted(Loc.T("tc_no_server"))); return; }
        var now = DateTimeOffset.UtcNow;
        if (_tours.Count > 0)
        {
            TrHost.Children.Add(TrSection(Loc.T("tc_mine")));
            var wrap = new WrapPanel();
            foreach (var t in _tours) wrap.Children.Add(TrCard(_listed.FirstOrDefault(l => l.Id == t.TournamentId), t, now));
            TrHost.Children.Add(wrap);
        }
        var mine = _tours.Select(t => t.TournamentId).ToHashSet();
        var others = _listed.Where(l => !mine.Contains(l.Id)).ToList();
        TrHost.Children.Add(TrSection(Loc.T("tc_upcoming")));
        if (others.Count == 0) TrHost.Children.Add(TrMuted(_listedAt == DateTime.MinValue ? Loc.T("fr_loading") : Loc.T("tc_empty")));
        else
        {
            var wrap = new WrapPanel();
            foreach (var l in others) wrap.Children.Add(TrCard(l, null, now));
            TrHost.Children.Add(wrap);
        }
        var recent = _recent.Where(r => !mine.Contains(r.Id) && others.All(o => o.Id != r.Id)).ToList();
        if (recent.Count > 0)
        {
            TrHost.Children.Add(TrSection(Loc.T("tc_recent")));
            var wrap = new WrapPanel();
            foreach (var r in recent) wrap.Children.Add(TrCard(r, null, now, done: true));
            TrHost.Children.Add(wrap);
        }
        if (TourAccount() == null) TrHost.Children.Add(TrMuted(Loc.T("tc_need_account")));
        TrHost.Children.Add(TrMuted(Loc.T("tc_how")));
    }

    private TextBlock TrSection(string text) => new() { Text = text.ToUpper(UiCulture), FontSize = 12, FontWeight = FontWeights.Black, Foreground = (Brush)FindResource("OrangeBrush"), Margin = new Thickness(0, 6, 0, 10) };
    private TextBlock TrMuted(string text) => new() { Text = text, FontSize = 12, Foreground = (Brush)FindResource("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 12) };

    /// <summary>Karte eines Turniers: öffentliche Daten (l) und, falls angemeldet, der eigene Stand (s).</summary>
    private Border TrCard(TournamentService.Listed? l, TournamentService.Signup? s, DateTimeOffset now, bool done = false)
    {
        var name = l?.Name ?? s!.Name;
        var start = l?.Start ?? s!.Start;
        var state = l?.State ?? s!.State;
        var id = l?.Id ?? s!.TournamentId;
        var page = l?.PageUrl ?? s!.PageUrl;
        var running = !done && (state == "running" || (start <= now && start != DateTimeOffset.MinValue));
        var full = l != null && l.MaxEntries > 0 && l.Entries >= l.MaxEntries;
        var needsCheckIn = s != null && s.Open && !s.CheckedIn && !running;

        string chip; Brush chipBrush = (Brush)FindResource("OrangeBrush");
        if (done) { chip = Loc.T("tc_chip_finished"); chipBrush = (Brush)FindResource("MutedBrush"); }
        else if (running) { chip = Loc.T("tc_chip_live"); chipBrush = OkBrush; }
        else if (s != null && s.CheckedIn) { chip = Loc.T("tc_chip_done"); chipBrush = OkBrush; }
        else if (needsCheckIn || state == "checkin") chip = Loc.T("tc_chip_checkin");
        else if (s != null) chip = Loc.T(s.EntryState == "waiting" ? "tc_chip_waiting" : "tc_chip_in");
        else if (l != null && l.SignupOpen) chip = Loc.T(full ? "tc_chip_full" : "tc_chip_open");
        else { chip = Loc.T("tc_chip_closed"); chipBrush = (Brush)FindResource("MutedBrush"); }

        var card = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var chipEl = new Border { Style = (Style)FindResource("Chip"), Background = chipBrush, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 2, 0, 0),
                                  Child = new TextBlock { Text = chip, FontSize = 10, FontWeight = FontWeights.Black, Foreground = (Brush)FindResource("InkBrush") } };
        DockPanel.SetDock(chipEl, Dock.Right);
        head.Children.Add(chipEl);
        head.Children.Add(new TextBlock { Text = name, FontSize = 17, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        card.Children.Add(head);
        if (!done && !running && start > now) card.Children.Add(new TextBlock { Text = Countdown(start - now), Foreground = (Brush)FindResource("OrangeBrush"), FontWeight = FontWeights.Bold, FontSize = 13, Margin = new Thickness(0, 0, 0, 8) });

        var facts = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        facts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        facts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        void Row(string k, string v)
        {
            if (v == "") return;
            facts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var r = facts.RowDefinitions.Count - 1;
            var a = new TextBlock { Text = k, Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12, Margin = new Thickness(0, 0, 14, 4) };
            var b = new TextBlock { Text = v, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
            Grid.SetRow(a, r); Grid.SetRow(b, r); Grid.SetColumn(b, 1);
            facts.Children.Add(a); facts.Children.Add(b);
        }
        Row(Loc.T("tc_f_start"), start != DateTimeOffset.MinValue ? EventTime(start) : "");
        Row(Loc.T("tc_f_format"), FormatText(l?.TeamSize ?? s!.TeamSize, l?.Matches ?? 0));
        Row(Loc.T("tc_f_region"), (l?.Region ?? "").ToUpperInvariant());
        Row(Loc.T("tc_f_entries"), l != null ? EntriesText(l) : "");
        Row(Loc.T("tc_f_org"), l?.Organizer ?? "");
        if (s != null)
        {
            var role = s.Role switch { "captain" => Loc.T("tc_role_captain"), "co_captain" => Loc.T("tc_role_co_captain"), "member" => Loc.T("tc_role_member"), _ => "" };
            Row(Loc.T("tc_f_team"), string.Join(" · ", new[] { s.EntryName, role }.Where(x => x != "")));
        }
        card.Children.Add(facts);

        // Check-in-Zeile
        var opens = s?.Opens ?? l?.CheckinOpens;
        var closes = s?.Closes ?? l?.CheckinCloses;
        string ciLine = "";
        if (s != null && !running)
            ciLine = s.CheckedIn ? Loc.T("tc_st_done")
                : needsCheckIn ? Loc.T("tc_st_open", EventTime(closes!.Value), Countdown(closes!.Value - now))
                : s.Reason == "not_open" && opens != null ? Loc.T("tc_st_not_open", EventTime(opens.Value))
                : s.Reason == "closed" ? Loc.T("tc_st_closed") : s.Reason == "entry_out" ? Loc.T("tc_st_out") : "";
        else if (!done && !running && opens != null && opens > now) ciLine = Loc.T("tc_st_not_open", EventTime(opens.Value));
        if (ciLine != "") card.Children.Add(new TextBlock { Text = ciLine, FontWeight = FontWeights.Bold, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                                                            Foreground = needsCheckIn ? (Brush)FindResource("OrangeBrush") : Brushes.White, Margin = new Thickness(0, 6, 0, 0) });
        if (l != null && l.Description.Trim() != "")
        {
            var d = l.Description.Trim();
            card.Children.Add(new TextBlock { Text = d.Length > 240 ? d[..237] + "…" : d, FontSize = 12, Foreground = (Brush)FindResource("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        }

        if (done && l is { Winners.Count: > 0 })
        {
            // Arabisch: jeden Namen mit LRM einrahmen, damit „[TAG] Name“ nicht umsortiert wird
            var rtl = Loc.I.Flow == FlowDirection.RightToLeft;
            var names = rtl ? string.Join("\u200F · ", l.Winners.Select(w => "\u200E" + w + "\u200E")) : string.Join(" · ", l.Winners);
            var win = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var trophy = new TextBlock { Text = "\uf091", Style = (Style)FindResource("Icon"), Foreground = (Brush)FindResource("OrangeBrush"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 8, 0) };
            DockPanel.SetDock(trophy, Dock.Left);
            win.Children.Add(trophy);
            win.Children.Add(new TextBlock { Text = Loc.T("tc_winners", names), FontWeight = FontWeights.Bold, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            card.Children.Add(win);
        }

        var buttons = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        if (needsCheckIn && s!.CanCheckIn)
        {
            var b = new Button { Content = Loc.T("tc_checkin"), Style = (Style)FindResource("PrimaryButton"), Padding = new Thickness(14, 7, 14, 7), FontSize = 11, Margin = new Thickness(0, 0, 8, 6), IsEnabled = !_tourCheckingIn };
            b.Click += async (_, _) => { b.IsEnabled = false; await CheckInAsync(s); };
            buttons.Children.Add(b);
        }
        else if (!done && s == null && l != null && l.SignupOpen && !full && !running && TourAccount() != null)
        {
            var b = new Button { Content = Loc.T("tc_signup"), Style = (Style)FindResource("PrimaryButton"), Padding = new Thickness(14, 7, 14, 7), FontSize = 11, Margin = new Thickness(0, 0, 8, 6) };
            b.Click += async (_, _) => await OpenTournamentPageAsync(id, page);
            buttons.Children.Add(b);
        }
        var p = new Button { Content = Loc.T(running ? "tc_follow" : "tc_page"), Padding = new Thickness(14, 6, 14, 6), FontSize = 11, Margin = new Thickness(0, 0, 8, 6) };
        p.Click += async (_, _) => await OpenTournamentPageAsync(id, page);
        if (!done || page != "") buttons.Children.Add(p);
        if (!done && !running && IcsFor(id) is { Length: > 0 } ics) { var c = CalendarButton(ics); c.Margin = new Thickness(0, 0, 8, 6); buttons.Children.Add(c); }
        if (buttons.Children.Count > 0) card.Children.Add(buttons);

        return new Border
        {
            Child = card, Width = 380, Margin = new Thickness(0, 0, 14, 14), Padding = new Thickness(18, 14, 18, 12), CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(0xB3, 0x0E, 0x16, 0x21)),
            BorderBrush = needsCheckIn || (s == null && chip == Loc.T("tc_chip_open")) ? (Brush)FindResource("OrangeBrush") : running ? OkBrush : (Brush)FindResource("LineBrush"),
            BorderThickness = new Thickness(1)
        };
    }
}
