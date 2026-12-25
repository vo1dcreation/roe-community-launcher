using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>Event-Countdown auf der Spielen-Seite und Start über Steams „Spielen“-Knopf.</summary>
public partial class MainWindow
{
    /// <summary>Startoption in Steam: "&lt;Launcher&gt;" --steam %command%. Steams eigener Spielbefehl danach wird ignoriert.</summary>
    public const string SteamArg = "--steam";
    private const int SteamDelaySeconds = 3;

    private readonly DispatcherTimer _eventTimer = new() { Interval = TimeSpan.FromSeconds(20) };
    private readonly DispatcherTimer _steamTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _eventId;
    private int _steamLeft;
    private bool _steamCloseAfterGame;

    private void InitEventsAndSteam()
    {
        _eventTimer.Tick += (_, _) => RenderEvent();
        _steamTimer.Tick += (_, _) => SteamTick();
        // Minimiert: keine Serverabfragen (siehe StatsTickAsync); beim Wiederherstellen sofort aktualisieren
        StateChanged += async (_, _) => { if (WindowState != WindowState.Minimized && !HoldPolling) await StatsTickAsync(); };
        // Im Spiel per Alt+Tab nach vorn geholt: sofort aktuelle Zahlen und Matches zeigen
        Activated += async (_, _) =>
        {
            if (!_gameRunning) return;
            await StatsTickAsync();
            await RefreshLiveAsync(true);
        };
        SteamLineBox.Text = $"\"{Environment.ProcessPath ?? UpdateInstaller.ExePath}\" {SteamArg} %command%";

        // Ein zweiter Start (Doppelklick oder Steams „Spielen“), während der Launcher schon offen ist
        InstanceSignal.Listen(InstanceSignal.Activate, () => Dispatcher.BeginInvoke(() => BringToFront()));
        InstanceSignal.Listen(InstanceSignal.SteamPlay, () => Dispatcher.BeginInvoke(() =>
        {
            BringToFront();
            StartSteamCountdown(closeAfterGame: false); // Steam sieht nur den kurzen zweiten Prozess, daher hier nicht schließen
        }));
    }

    /// <summary>Zeile anhängen und nur die letzten 400 Zeilen behalten (Live-Protokolle wachsen sonst über Stunden).</summary>
    private static void AppendCapped(System.Windows.Controls.TextBox box, string line, int maxLines = 400)
    {
        box.AppendText(line + "\n");
        // Zeilen selbst zählen: TextBox.LineCount ist bei ausgeblendeten Feldern -1
        var text = box.Text;
        var lines = text.Count(c => c == '\n');
        if (lines > maxLines + 50)
        {
            int drop = lines - maxLines, i = -1;
            while (drop-- > 0) i = text.IndexOf('\n', i + 1);
            box.Text = text[(i + 1)..];
        }
        box.ScrollToEnd();
    }

    private void BringToFront()
    {
        if (_closed) return;   // Klick auf einen Hinweis nach dem Schließen: Fenster nicht erneut zeigen
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    // ---------- Event-Countdown ----------

    /// <summary>Uhrzeit in der Ortszeit des Spielers, Wochentag in der Sprache des Launchers.</summary>
    private static string EventTime(DateTimeOffset when)
    {
        var local = when.ToLocalTime();
        CultureInfo ci;
        try { ci = CultureInfo.GetCultureInfo(Loc.Lang switch { "zh" => "zh-CN", "ar" => "ar-AE", var l => l }); } catch { ci = CultureInfo.CurrentCulture; }
        return $"{local.ToString("ddd", ci)}, {local.ToString("d", ci)} {local.ToString("HH:mm", ci)}";
    }

    private static string Countdown(TimeSpan left)
    {
        if (left.TotalDays >= 1) return Loc.T("ev_in_d", (int)left.TotalDays, left.Hours);
        if (left.TotalHours >= 1) return Loc.T("ev_in_h", (int)left.TotalHours, left.Minutes);
        return Loc.T("ev_in_m", Math.Max(1, (int)Math.Ceiling(left.TotalMinutes)));
    }

    /// <summary>Nächstes oder laufendes Event (News-Eintrag mit „start“). Ohne Event bleibt die Leiste verborgen.</summary>
    private void RenderEvent()
    {
        var now = DateTimeOffset.Now;
        // Ein Event zum selben Turnier, das schon die Turnierleiste zeigt, nicht doppelt anzeigen
        bool Duplicate(NewsEntry n) => SameAsTourBanner(n.TitleText) || (_hoursFrom is { } hf && n.Id.StartsWith("matchmaking", StringComparison.OrdinalIgnoreCase) && n.Start is { } ns && (ns - hf).Duration() < TimeSpan.FromMinutes(2));
        var events = _news.Where(n => n.Start != null && n.End > now).ToList();
        var ev = events.Where(n => !Duplicate(n)).OrderBy(n => n.Start).FirstOrDefault();
        _eventId = ev?.Id;
        EventBanner.Visibility = ev != null ? Visibility.Visible : Visibility.Collapsed;
        // Dieselbe Meldung nicht zweimal: weder neben der Event-Zeile noch als Zwilling eines unterdrückten Events
        NewsBanner.Visibility = _newsTopId != null && _newsTopId != ev?.Id && !events.Any(n => n.Id == _newsTopId && Duplicate(n))
            ? Visibility.Visible : Visibility.Collapsed;
        ArrangeNotices();
        if (ev == null) { _eventTimer.Stop(); return; }
        if (!_eventTimer.IsEnabled) _eventTimer.Start();

        var live = ev.Start <= now;
        EventChipText.Text = Loc.T(live ? "ev_live" : "ev_next");
        EventChip.Background = live ? OkBrush : NewsBrush("event");
        EventTitle.Text = ev.TitleText;
        EventWhen.Text = live
            ? Loc.T("ev_local", Loc.T("ev_until", EventTime(ev.End!.Value)))
            : Loc.T("ev_local", EventTime(ev.Start!.Value));
        EventCountdown.Text = live ? "" : Countdown(ev.Start!.Value - now);
        EventCountdown.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
        EventText.ToolTip = EventTitle.Text + "\n" + EventWhen.Text;
    }

    private void EventOpen_Click(object sender, RoutedEventArgs e)
    {
        var id = _eventId;
        ShowPage("news");
        if (id != null) ShowArticle(id);
    }

    // ---------- Start über Steam ----------

    private void StartSteamCountdown(bool closeAfterGame)
    {
        if (_busy || _steamTimer.IsEnabled) return;
        if (!HasGame || SelectedServer == null)
        {
            AddLog(Loc.T("steam_notready"));
            return;
        }
        _steamCloseAfterGame = closeAfterGame;
        _steamLeft = SteamDelaySeconds;
        ShowPage("play");
        SteamBannerText.Text = Loc.T("steam_count", _steamLeft);
        SteamBanner.Visibility = Visibility.Visible;
        ActivityLog.Sys($"start from Steam ({SteamArg})");
        _steamTimer.Start();
    }

    private async void SteamTick()
    {
        _steamLeft--;
        if (_steamLeft > 0) { SteamBannerText.Text = Loc.T("steam_count", _steamLeft); return; }
        _steamTimer.Stop();
        SteamBanner.Visibility = Visibility.Collapsed;
        var ok = await PlayAsync();
        // Von Steam gestartet: Dieser Prozess muss nach dem Spiel enden, damit Steam das Spielende (und die Spielzeit) erkennt.
        // Damit der Launcher trotzdem offen bleibt, startet er sich vorher über den Explorer neu (nicht als Kind dieses
        // Prozesses, sonst würde Steam ihn weiter als laufendes Spiel zählen).
        if (ok && _steamCloseAfterGame) { RestartOutsideSteam(); _exiting = true; Close(); }
        _steamCloseAfterGame = false;
    }

    private void RestartOutsideSteam()
    {
        try
        {
            ((App)Application.Current).ReleaseSingleInstance();
            var exe = SteamExe;
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(explorer) { ArgumentList = { exe }, UseShellExecute = false });
            ActivityLog.Sys("after Steam game: launcher reopened outside Steam");
        }
        catch (Exception ex) { Services.Log.Write("reopen after Steam: " + ex.Message); }
    }

    private void SteamCancel_Click(object sender, RoutedEventArgs e)
    {
        _steamTimer.Stop();
        _steamCloseAfterGame = false;
        SteamBanner.Visibility = Visibility.Collapsed;
        AddLog(Loc.T("steam_cancelled"));
    }

    private string SteamExe => Environment.ProcessPath ?? UpdateInstaller.ExePath;

    private (SteamLaunchSetup State, string Current) SteamSetup() =>
        SteamLocator.LaunchOptionState(_cfg.SteamAppId, SteamExe, SteamArg);

    /// <summary>Einstellungen: zeigt, ob die Startoption in Steam eingetragen ist.</summary>
    private void ShowSteamState()
    {
        var (state, current) = SteamSetup();
        (SteamStateText.Text, SteamStateText.Foreground) = state switch
        {
            SteamLaunchSetup.Ours => (Loc.T("steam_state_ours"), OkBrush),
            SteamLaunchSetup.Other => (Loc.T("steam_state_other", current), BadBrush),
            SteamLaunchSetup.NoSteam => (Loc.T("steam_notfound"), BadBrush),
            _ => (Loc.T(_u.SteamLaunchConfirmed ? "steam_state_confirmed" : "steam_state_missing"), (System.Windows.Media.Brush)FindResource("MutedBrush"))
        };
    }

    /// <summary>
    /// Knopf „Über Steam“: Steam startet das Spiel (Spielzeit, Overlay) – über die Startoption ruft Steam dabei diesen Launcher
    /// mit --steam auf. Dieser Launcher gibt dafür ab und beendet sich; der von Steam gestartete übernimmt mit Countdown.
    /// </summary>
    private void SteamPlay_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _installing || _steamTimer.IsEnabled) return;
        var (state, current) = SteamSetup();
        if (state == SteamLaunchSetup.NoSteam)
        {
            Dlg.Show(this, Loc.T("steam_notfound"), Loc.T("steam_h"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (state != SteamLaunchSetup.Ours && !(state == SteamLaunchSetup.Missing && _u.SteamLaunchConfirmed))
        {
            try { Clipboard.SetText(SteamLineBox.Text); } catch { }
            var text = state == SteamLaunchSetup.Other
                ? Loc.T("steam_need_other", current, SteamLineBox.Text)
                : Loc.T("steam_need_setup", SteamLineBox.Text);
            if (Dlg.Show(this, text, Loc.T("steam_h"), MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            _u.SteamLaunchConfirmed = true;
            SettingsService.Save(_u);
        }

        try
        {
            ActivityLog.Sys($"steam://rungameid/{_cfg.SteamAppId} (hand over to Steam)");
            ((App)Application.Current).ReleaseSingleInstance();
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo($"steam://rungameid/{_cfg.SteamAppId}") { UseShellExecute = true });
            AddLog(Loc.T("steam_starting"));
            _exiting = true;
            Close();
        }
        catch (Exception ex)
        {
            Services.Log.Write("steam start: " + ex.Message);
            ((App)Application.Current).ReacquireSingleInstance();   // wir laufen weiter: Sperre zurückholen
            Dlg.Show(this, ex.Message, Loc.T("steam_h"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---------- Ping ----------
    /// <summary>Antwortzeit zum Spielserver: Dauer des TCP-Verbindungsaufbaus zum Lobby-Port (wie ihn das Spiel nutzt), ohne Daten zu senden.</summary>
    private async Task UpdatePingAsync()
    {
        var ip = _serverIp;
        if (ip == null) return;
        // UI-Testmodus: fester Wert, kein Socket
        if (UiTestMode.Active) { UiTestMode.Log("PING fixture 23 ms (no socket)"); ShowPing(23); return; }
        int? ms = null;
        try
        {
            using var probe = OwnLobbyProbes.Begin();
            using var tcp = new System.Net.Sockets.TcpClient();
            using var cts = new CancellationTokenSource(2000);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await tcp.ConnectAsync(ip, RoePaths.LobbyPort, cts.Token);
            ms = (int)Math.Max(1, sw.ElapsedMilliseconds);
        }
        catch { }
        if (ip == _serverIp) ShowPing(ms);
    }

    private void ShowPing(int? ms)
    {
        if (ms == null) { PingText.Visibility = StatPing.Visibility = Visibility.Collapsed; return; }
        var brush = ms < 80 ? OkBrush : ms < 160 ? (System.Windows.Media.Brush)FindResource("OrangeBrush") : BadBrush;
        foreach (var t in new[] { PingText, StatPing })
        {
            t.Text = "● " + Loc.T("ping_ms", ms);
            t.Foreground = brush;
            t.Visibility = Visibility.Visible;
        }
    }

    // ---------- Problem melden ----------
    private void Report_Click(object sender, RoutedEventArgs e)
    {
        if (!ReportService.Configured(_cfg.SupportUrl))
        {
            Dlg.Show(this, Loc.T("rep_off"), Loc.T("btn_report"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        OpenReport("");
    }

    private void SteamCopy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(SteamLineBox.Text);
            SteamCopyNote.Visibility = Visibility.Visible;
        }
        catch (Exception ex) { Services.Log.Write("clipboard: " + ex.Message); }
    }
}
