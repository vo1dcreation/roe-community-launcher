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
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _tourTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly DispatcherTimer _tourTick = new() { Interval = TimeSpan.FromSeconds(30) };
    private List<TournamentService.Signup> _tours = new();
    private Dictionary<long, string> _tourIcs = new();
    private DateTime _tourIcsAt = DateTime.MinValue;
    private bool _tourBusy;
    private string _tourKey = "";

    private void InitTournaments()
    {
        _tourTimer.Tick += async (_, _) => await RefreshTournamentsAsync();
        _tourTick.Tick += (_, _) => { if (_tours.Count > 0) RenderTournaments(); };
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

    private async Task RefreshTournamentsAsync()
    {
        if (_tourBusy || _gameRunning) return;
        var acc = TourAccount();
        var key = acc is { } a ? a.Host + "|" + a.Token[..8] : "";
        if (key != _tourKey) { _tours.Clear(); _tourKey = key; RenderTournaments(); }
        if (acc is not { } ta) return;
        _tourBusy = true;
        try
        {
            var r = await TournamentService.CheckinsAsync(ta.Host, ta.Token);
            if (key != _tourKey) return;   // inzwischen anderes Konto
            if (r == null) { _tours.Clear(); _tourTimer.Interval = TimeSpan.FromMinutes(30); RenderTournaments(); return; }
            _tours = r.Signups.Where(s => s.EntryState is "in" or "waiting" && s.State != "finished").OrderBy(s => s.Start).ToList();
            _tourTimer.Interval = TimeSpan.FromSeconds(r.NextPoll);
            if (_tours.Count > 0 && DateTime.UtcNow - _tourIcsAt > TimeSpan.FromMinutes(30))
            {
                _tourIcsAt = DateTime.UtcNow;
                _tourIcs = await TournamentService.CalendarLinksAsync(ta.Host);
            }
            RenderTournaments();
            NotifyTournaments();
        }
        catch (Exception ex) { Log.Write("tournaments: " + ex.Message); }
        finally { _tourBusy = false; }
    }

    private void RenderTournaments()
    {
        if (!IsInitialized) return;
        var t = _tours.FirstOrDefault();
        TourBanner.Visibility = t != null ? Visibility.Visible : Visibility.Collapsed;
        if (t == null) { TourBanner.Child = null; return; }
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
            var b = new Button { Content = Loc.T("tc_checkin"), Style = (Style)FindResource("PrimaryButton"), Padding = new Thickness(16, 7, 16, 7), FontSize = 11, Margin = new Thickness(12, 0, 0, 0) };
            b.Click += async (_, _) => { b.IsEnabled = false; await CheckInAsync(t); };
            buttons.Children.Add(b);
        }
        var page = new Button { Content = Loc.T("tc_page"), Padding = new Thickness(14, 6, 14, 6), FontSize = 11, Margin = new Thickness(8, 0, 0, 0) };
        page.Click += async (_, _) => await OpenTournamentPageAsync(t);
        buttons.Children.Add(page);
        if (_tourIcs.TryGetValue(t.TournamentId, out var ics) && !running)
        {
            var cal = new Button { Padding = new Thickness(10, 6, 10, 6), FontSize = 11, Margin = new Thickness(8, 0, 0, 0), ToolTip = Loc.T("tc_calendar_tip"),
                                   Content = new TextBlock { Text = "", Style = (Style)FindResource("Icon"), FontSize = 12, Margin = new Thickness(0) } };
            System.Windows.Automation.AutomationProperties.SetName(cal, Loc.T("tc_calendar_tip"));
            cal.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(ics) { UseShellExecute = true }); } catch { } };
            buttons.Children.Add(cal);
        }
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
        if (TourAccount() is not { } a) return;
        var (ok, error) = await TournamentService.CheckInAsync(a.Host, a.Token, t.EntryId);
        if (ok) AddLog(Loc.T("tc_done_ok", t.Name));
        else Dlg.Show(this, Loc.T(error switch { "closed" => "tc_err_closed", "out" => "tc_st_out", "denied" => "tc_err_denied", _ => "tc_err" }),
                      Loc.T("tc_nt_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
        await RefreshTournamentsAsync();
    }

    /// <summary>Turnierseite eingeloggt öffnen (Einmal-Link, 60 s). Geht das nicht, die öffentliche Seite.</summary>
    private async Task OpenTournamentPageAsync(TournamentService.Signup t)
    {
        if (TourAccount() is not { } a) return;
        if (Dlg.Show(this, Loc.T("tour_confirm", $"https://{a.Host}"), Loc.T("nav_tournaments"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        string? url = null;
        try { url = await TournamentService.LoginLinkAsync(a.Host, a.Token, t.TournamentId); }
        catch (Exception ex) { Log.Write("login link: " + ex.Message); }
        url ??= t.PageUrl != "" ? t.PageUrl : null;
        if (url == null) return;
        ActivityLog.Net($"browser: {new Uri(url).Host} (tournament, one-time login)");
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }
}
