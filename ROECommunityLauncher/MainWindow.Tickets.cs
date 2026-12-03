using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using ROECommunityLauncher.Models;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Antworten auf eigene Meldungen: Der Launcher merkt sich Ticketnummer und Code und fragt beim Start, alle 10 Minuten
/// und beim Zurückkehren ins Fenster (frühestens 2 Minuten nach der letzten Abfrage) nach, solange ein Ticket offen ist.
/// Neue Antwort → Knopf in der Seitenleiste.
/// Tickets fallen nach 60 Tagen oder nach gelesener Antwort auf ein geschlossenes Ticket aus der Liste.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _ticketTimer = new() { Interval = TimeSpan.FromMinutes(10) };
    private DateTime _ticketAt = DateTime.MinValue;
    private readonly Dictionary<string, ReportService.TicketState> _ticketNew = new();
    private bool _ticketBusy;

    private void InitTickets()
    {
        _ticketTimer.Tick += async (_, _) => await CheckTicketsAsync();
        _ticketTimer.Start();
        Loaded += async (_, _) => { await Task.Delay(TimeSpan.FromSeconds(6)); await CheckTicketsAsync(); };
        Activated += async (_, _) => { if (DateTime.UtcNow - _ticketAt > TimeSpan.FromMinutes(2)) await CheckTicketsAsync(); };
        Loc.Changed += ShowTicketButton;
    }

    private void OpenReport(string preset)
    {
        var server = SelectedServer?.Address ?? "";
        var system = ReportService.SystemInfo(server, Dx12Box.IsChecked == true, VoiceBox.IsChecked == true, _s.Firewall);
        var w = new ReportWindow(this, _cfg.SupportUrl, server, system, preset);
        w.ShowDialog();
        if (w.Sent is { } r)
        {
            _u.Tickets.RemoveAll(t => t.Ticket == r.Ticket);
            _u.Tickets.Add(new TicketRef { Ticket = r.Ticket, Code = r.Code, Created = DateTime.UtcNow, Status = "new" });
            while (_u.Tickets.Count > 10) _u.Tickets.RemoveAt(0);
            SettingsService.Save(_u);
        }
    }

    private async Task CheckTicketsAsync()
    {
        if (_ticketBusy || !ReportService.Configured(_cfg.SupportUrl)) return;
        // Alte Einträge entfernen
        if (_u.Tickets.RemoveAll(t => DateTime.UtcNow - t.Created > TimeSpan.FromDays(60)) > 0) SettingsService.Save(_u);
        var ask = _u.Tickets.Where(t => t.Status != "closed").ToList();
        if (ask.Count == 0) return;
        _ticketBusy = true;
        _ticketAt = DateTime.UtcNow;
        try
        {
            var states = await ReportService.TicketStatesAsync(_cfg.SupportUrl, ask);
            foreach (var st in states)
            {
                var t = _u.Tickets.FirstOrDefault(x => x.Ticket == st.Ticket);
                if (t == null) continue;
                t.Status = st.Status;
                if (st.Answered != "" && st.Answer != "" && st.Answered != t.Seen) _ticketNew[st.Ticket] = st;
            }
            SettingsService.Save(_u);
            ShowTicketButton();
            if (_ticketNew.Count > 0 && _u.ChatFlash) TaskbarFlash.Start(this);
        }
        catch (Exception ex) { Services.Log.Write("ticket status: " + ex.Message); }
        finally { _ticketBusy = false; }
    }

    private void ShowTicketButton()
    {
        if (!IsInitialized) return;
        var first = _ticketNew.Values.FirstOrDefault();
        SideTicketButton.Visibility = first != null ? Visibility.Visible : Visibility.Collapsed;
        if (first != null) SideTicketText.Text = Loc.T("tk_new", first.Ticket);
    }

    private void SideTicket_Click(object sender, RoutedEventArgs e)
    {
        var st = _ticketNew.Values.FirstOrDefault();
        if (st == null) return;
        var when = DateTime.TryParse(st.Answered, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var d)
            ? d.ToLocalTime().ToString("g") : "";
        var open = Dlg.Show(this, Loc.T("tk_answer", st.Ticket, when, st.Answer), Loc.T("tk_title"), MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes;
        var t = _u.Tickets.FirstOrDefault(x => x.Ticket == st.Ticket);
        if (t != null)
        {
            t.Seen = st.Answered;
            if (t.Status == "closed") _u.Tickets.Remove(t);
            SettingsService.Save(_u);
        }
        _ticketNew.Remove(st.Ticket);
        ShowTicketButton();
        if (open)
            try { Process.Start(new ProcessStartInfo(ReportService.StatusUrl(_cfg.SupportUrl, st.Ticket)) { UseShellExecute = true }); } catch { }
    }
}
