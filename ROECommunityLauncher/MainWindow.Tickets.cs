using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ROECommunityLauncher.Models;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Eigene Meldungen: Tickets hängen am angemeldeten Spielkonto (auch von anderen PCs) und zusätzlich an gespeicherter
/// Nummer und Code (ältere Tickets, Meldungen ohne Konto). Abfrage beim Start, alle 5 Minuten und beim Zurückkehren
/// ins Fenster (frühestens 2 Minuten nach der letzten). Neue Antwort → Knopf in der Seitenleiste; „Meine Tickets“ zeigt
/// Meldung und Antwort direkt im Launcher, ohne Statusseite und ohne Code.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _ticketTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private DateTime _ticketAt = DateTime.MinValue;
    private readonly Dictionary<string, ReportService.TicketState> _ticketNew = new();
    private bool _ticketBusy;
    private List<ReportService.TicketView> _ticketList = new();

    private ReportService.TicketAccount? TicketAccount =>
        RmWho is { } w && ReportService.Configured(_cfg.SupportUrl) ? new ReportService.TicketAccount(w.Server, w.Name, w.Owner) : null;

    private void InitTickets()
    {
        _ticketTimer.Tick += async (_, _) => await CheckTicketsAsync();
        _ticketTimer.Start();
        OnReady(async () => { await Task.Delay(TimeSpan.FromSeconds(6)); await CheckTicketsAsync(); });
        Activated += async (_, _) => { if (DateTime.UtcNow - _ticketAt > TimeSpan.FromMinutes(2)) await CheckTicketsAsync(); };
        Loc.Changed += ShowTicketButton;
    }

    /// <summary>Anderes Konto: Tickets des vorigen nicht weiter zeigen und neu abfragen.</summary>
    private void ResetTickets(bool recheck)
    {
        _ticketList = new(); _ticketNew.Clear();
        ShowTicketButton();
        if (recheck) _ = CheckTicketsAsync(true);
    }

    private void OpenReport(string preset)
    {
        var server = SelectedServer?.Address ?? "";
        var system = ReportService.SystemInfo(server, Dx12Box.IsChecked == true, VoiceBox.IsChecked == true, _s.Firewall);
        var w = new ReportWindow(this, _cfg.SupportUrl, server, system, preset, TicketAccount, _ticketList.Count);
        w.ShowDialog();
        if (w.WantsMyTickets) { ShowMyTickets(); return; }
        if (w.Sent is { } r)
        {
            _u.Tickets.RemoveAll(t => t.Ticket == r.Ticket);
            _u.Tickets.Add(new TicketRef { Ticket = r.Ticket, Code = r.Code, Created = DateTime.UtcNow, Status = "new" });
            TrimTickets();
            SettingsService.Save(_u);
            _ = CheckTicketsAsync(true);
        }
    }

    /// <summary>Tickets mit Code bleiben immer; von den Konto-Tickets (ohne Code) die neuesten 50 behalten, älteste zuerst entfernen.</summary>
    private void TrimTickets()
    {
        var n = _u.Tickets.Count(t => t.Code == "") - 50;
        for (int i = 0; i < _u.Tickets.Count && n > 0; i++)
            if (_u.Tickets[i].Code == "") { _u.Tickets.RemoveAt(i--); n--; }
    }

    private async Task CheckTicketsAsync(bool force = false)
    {
        if (_ticketBusy || !ReportService.Community(_cfg.SupportUrl)) return;
        // Alte Einträge entfernen
        // (nur mit Code: Konto-Tickets kämen sonst bei jeder Abfrage ohne „gesehen“ zurück und würden erneut gemeldet)
        if (_u.Tickets.RemoveAll(t => t.Code != "" && DateTime.UtcNow - t.Created > TimeSpan.FromDays(60)) > 0) SettingsService.Save(_u);
        var account = TicketAccount;
        var ask = _u.Tickets.Where(t => t.Code != "" && t.Status != "closed").ToList();
        if (ask.Count == 0 && account == null) { _ticketList.Clear(); ShowTicketButton(); return; }
        _ticketBusy = true;
        _ticketAt = DateTime.UtcNow;
        try
        {
            var list = await ReportService.MyTicketsAsync(_cfg.SupportUrl, account, ask);
            if (account != TicketAccount) return;   // inzwischen anderes Konto: Ergebnis verwerfen
            _ticketNew.Clear();
            foreach (var st in list)
            {
                var t = _u.Tickets.FirstOrDefault(x => x.Ticket == st.Ticket);
                if (t == null)
                {
                    // Ticket vom Konto (z. B. auf einem anderen PC gemeldet): nur zum Merken, ob die Antwort gelesen ist
                    var created = DateTime.TryParse(st.Created, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var c) ? c : DateTime.UtcNow;
                    t = new TicketRef { Ticket = st.Ticket, Code = "", Created = created };
                    _u.Tickets.Add(t);
                }
                t.Status = st.Status;
                if (st.Answered != "" && st.Answer != "" && st.Answered != t.Seen)
                    _ticketNew[st.Ticket] = new ReportService.TicketState(st.Ticket, st.Status, st.Answered, st.Answer);
            }
            TrimTickets();
            SettingsService.Save(_u);
            _ticketList = list;
            ShowTicketButton();
            if (_ticketNew.Count > 0 && _u.ChatFlash) TaskbarFlash.Start(this);
        }
        catch (Exception ex) { Services.Log.Write("tickets: " + ex.Message); }
        finally
        {
            _ticketBusy = false;
            if (account != TicketAccount) _ = CheckTicketsAsync(true);   // Konto währenddessen gewechselt: gleich nochmal
        }
    }

    private void ShowTicketButton()
    {
        if (!IsInitialized) return;
        var first = _ticketNew.Values.FirstOrDefault();
        SideTicketButton.Visibility = first != null ? Visibility.Visible : Visibility.Collapsed;
        if (first != null) SideTicketText.Text = _ticketNew.Count > 1 ? Loc.T("tk_new_many", _ticketNew.Count) : Loc.T("tk_new", first.Ticket);
        // Nur offene Tickets zählen: erledigte bleiben über „Problem melden“ → „Meine Tickets“ erreichbar
        var open = _ticketList.Count(t => t.Status != "closed");
        SideMyTicketsButton.Visibility = open > 0 && first == null ? Visibility.Visible : Visibility.Collapsed;
        SideMyTicketsText.Text = Loc.T("tk_mine_btn", open);
    }

    private void SideTicket_Click(object sender, RoutedEventArgs e) => ShowMyTickets();

    /// <summary>„Meine Tickets“: jede Meldung mit Stand, eigenem Text und Antwort. Öffnen markiert alle Antworten als gelesen.</summary>
    private void ShowMyTickets()
    {
        var list = new StackPanel();
        if (_ticketList.Count == 0)
            list.Children.Add(new TextBlock { Text = Loc.T("tk_mine_empty"), Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) });
        foreach (var t in _ticketList)
        {
            var isNew = _ticketNew.ContainsKey(t.Ticket);
            var card = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var badge = new Border
            {
                CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(10, 0, 0, 0),
                Background = new SolidColorBrush(t.Status switch { "answered" => Color.FromRgb(0x2E, 0x7D, 0x4F), "closed" => Color.FromRgb(0x44, 0x4C, 0x58), _ => Color.FromRgb(0x8A, 0x5A, 0x12) }),
                Child = new TextBlock { Text = Loc.T("tk_status_" + (t.Status is "new" or "open" or "answered" or "closed" ? t.Status : "open")), FontSize = 11, FontWeight = FontWeights.Bold }
            };
            DockPanel.SetDock(badge, Dock.Right);
            head.Children.Add(badge);
            head.Children.Add(new TextBlock
            {
                Text = $"{t.Ticket}  ·  {Loc.T("rep_cat_" + t.Category)}  ·  {Local(t.Created)}" + (isNew ? "  ·  " + Loc.T("tk_unread") : ""),
                FontWeight = FontWeights.Bold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
            });
            card.Children.Add(head);
            card.Children.Add(new TextBlock { Text = Loc.T("tk_yours"), FontSize = 11, Opacity = 0.6, Margin = new Thickness(0, 2, 0, 2) });
            card.Children.Add(new TextBox
            {
                Text = t.Description, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)), Padding = new Thickness(0), MaxHeight = 140,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            });
            if (t.Answer != "")
            {
                var ans = new StackPanel();
                ans.Children.Add(new TextBlock { Text = Loc.T("tk_reply", Local(t.Answered)), FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, 0, 0, 3) });
                ans.Children.Add(new TextBox
                {
                    Text = t.Answer, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                    Foreground = Brushes.White, Padding = new Thickness(0)
                });
                card.Children.Add(new Border
                {
                    Child = ans, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(12, 8, 12, 10), CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromArgb(0x22, 0x3C, 0xC8, 0x7A)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x3C, 0xC8, 0x7A)), BorderThickness = new Thickness(1)
                });
            }
            else card.Children.Add(new TextBlock { Text = Loc.T("tk_waiting"), FontSize = 12, Opacity = 0.6, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
            if (t.Status != "closed")
            {
                // „Problem gelöst“: schließt das Ticket auch im Support-Backend
                var solved = new Button { Content = Loc.T("tk_solved"), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = Loc.T("tk_solved_tip") };
                var id = t.Ticket;
                solved.Click += async (_, _) => { solved.IsEnabled = false; await CloseTicketAsync(id); };
                card.Children.Add(solved);
            }
            list.Children.Add(new Border
            {
                Child = card, Margin = new Thickness(0, 0, 0, 12), Padding = new Thickness(16, 12, 16, 12), CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(isNew ? Color.FromArgb(0x99, 0x3C, 0xC8, 0x7A) : Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1)
            });
        }
        var head2 = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var close = new Button { Content = Loc.T("btn_close"), Padding = new Thickness(14, 6, 14, 6) };
        close.Click += (_, _) => CloseProfileEditor();
        var report = new Button { Content = Loc.T("btn_report"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
        report.Click += (_, _) => { CloseProfileEditor(); OpenReport(""); };
        DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(report, Dock.Right);
        head2.Children.Add(close); head2.Children.Add(report);
        head2.Children.Add(new TextBlock { Text = Loc.T("tk_mine").ToUpper(UiCulture), FontSize = 18, FontWeight = FontWeights.Black, VerticalAlignment = VerticalAlignment.Center });
        var root = new DockPanel();
        DockPanel.SetDock(head2, Dock.Top);
        root.Children.Add(head2);
        if (TicketAccount == null)
        {
            var hint = new TextBlock { Text = Loc.T("tk_mine_noacc"), FontSize = 12, Opacity = 0.65, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(hint, Dock.Top);
            root.Children.Add(hint);
        }
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(300, ContentRoot.ActualHeight - 200) });
        CloseProfileEditor();
        ShowOverlay(root, Math.Min(820, Math.Max(560, ContentRoot.ActualWidth - 80)), false);

        // Alle gezeigten Antworten gelten als gelesen
        foreach (var st in _ticketNew.Values)
        {
            var r = _u.Tickets.FirstOrDefault(x => x.Ticket == st.Ticket);
            if (r != null) r.Seen = st.Answered;
        }
        _u.Tickets.RemoveAll(x => x.Status == "closed" && x.Seen != "" && x.Code != "" && TicketAccount == null && DateTime.UtcNow - x.Created > TimeSpan.FromDays(14));
        SettingsService.Save(_u);
        _ticketNew.Clear();
        ShowTicketButton();
    }

    private void SideMyTickets_Click(object sender, RoutedEventArgs e) => ShowMyTickets();

    private async Task CloseTicketAsync(string id)
    {
        try
        {
            var account = TicketAccount;
            var list = await ReportService.MyTicketsAsync(_cfg.SupportUrl, account, _u.Tickets.Where(t => t.Code != ""), id);
            foreach (var st in list)
                if (_u.Tickets.FirstOrDefault(x => x.Ticket == st.Ticket) is { } r) { r.Status = st.Status; if (st.Answered != "") r.Seen = st.Answered; }
            SettingsService.Save(_u);
            if (account != TicketAccount) return;   // inzwischen anderes Konto: Liste nicht übernehmen
            _ticketList = list;
            _ticketNew.Remove(id);
            ShowTicketButton();
            ShowMyTickets();
        }
        catch (Exception ex)
        {
            Services.Log.Write("tickets close: " + ex.Message);
            Dlg.Show(this, Loc.T("tk_solved_fail"), Loc.T("tk_mine"), MessageBoxButton.OK, MessageBoxImage.Warning);
            ShowMyTickets();
        }
    }

    private static string Local(string utc) =>
        DateTime.TryParse(utc, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var d)
            ? d.ToLocalTime().ToString("g") : "";
}
