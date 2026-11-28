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
        SteamLineBox.Text = $"\"{Environment.ProcessPath ?? UpdateInstaller.ExePath}\" {SteamArg} %command%";

        // Ein zweiter Start (Doppelklick oder Steams „Spielen“), während der Launcher schon offen ist
        InstanceSignal.Listen(InstanceSignal.Activate, () => Dispatcher.BeginInvoke(() => BringToFront()));
        InstanceSignal.Listen(InstanceSignal.SteamPlay, () => Dispatcher.BeginInvoke(() =>
        {
            BringToFront();
            StartSteamCountdown(closeAfterGame: false); // Steam sieht nur den kurzen zweiten Prozess, daher hier nicht schließen
        }));
    }

    private void BringToFront()
    {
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
        try { ci = CultureInfo.GetCultureInfo(Loc.Lang == "zh" ? "zh-CN" : Loc.Lang); } catch { ci = CultureInfo.CurrentCulture; }
        return $"{local.ToString("ddd", ci)}, {local.ToString("d", ci)} {local.ToString("t", ci)}";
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
        var ev = _news.Where(n => n.Start != null && n.End > now).OrderBy(n => n.Start).FirstOrDefault();
        _eventId = ev?.Id;
        EventBanner.Visibility = ev != null ? Visibility.Visible : Visibility.Collapsed;
        if (ev == null) { _eventTimer.Stop(); return; }
        if (!_eventTimer.IsEnabled) _eventTimer.Start();

        var live = ev.Start <= now;
        EventChipText.Text = Loc.T(live ? "ev_live" : "ev_next");
        EventChip.Background = live ? BadBrush : NewsBrush("event");
        EventTitle.Text = ev.TitleText;
        EventWhen.Text = live
            ? Loc.T("ev_local", Loc.T("ev_until", EventTime(ev.End!.Value)))
            : Loc.T("ev_local", EventTime(ev.Start!.Value));
        EventCountdown.Text = live ? "" : Countdown(ev.Start!.Value - now);
        EventCountdown.Visibility = live ? Visibility.Collapsed : Visibility.Visible;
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
        // Von Steam gestartet: nach dem Spiel schließen, damit Steam das Spielende (und die Spielzeit) richtig erkennt.
        if (ok && _steamCloseAfterGame) Close();
        _steamCloseAfterGame = false;
    }

    private void SteamCancel_Click(object sender, RoutedEventArgs e)
    {
        _steamTimer.Stop();
        _steamCloseAfterGame = false;
        SteamBanner.Visibility = Visibility.Collapsed;
        AddLog(Loc.T("steam_cancelled"));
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
