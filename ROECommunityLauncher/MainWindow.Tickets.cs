using System.Windows;
using System.Windows.Automation;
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
    // Antworten: Entwürfe, laufendes Senden und Fehler je Ticket (nur im Speicher, überlebt das Schließen der Ansicht)
    private readonly Dictionary<string, string> _ticketDraft = new();
    private readonly Dictionary<string, string> _ticketError = new();
    private readonly HashSet<string> _ticketSending = new();
    private UIElement? _ticketOverlay;   // die offene Ansicht „Meine Tickets“
    private ScrollViewer? _ticketScroll;
    private readonly Dictionary<string, TextBox> _ticketBoxes = new();   // Antwortfelder der gezeigten Ansicht
    private int _ticketGen;      // Antwort/„Problem gelöst“: ältere Abfragen sind damit überholt
    private int _ticketResets;   // Kontowechsel: laufendes Antworten/Schließen gehört zum vorigen Konto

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
        _ticketResets++;
        _ticketList = new(); _ticketNew.Clear();
        _ticketDraft.Clear(); _ticketError.Clear();
        if (TicketsOpen) CloseProfileEditor();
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
        // Auch erledigte mit Code (bis zur 60-Tage-Grenze): ohne Konto sähe man sie und spätere Antworten sonst nicht
        var ask = _u.Tickets.Where(t => t.Code != "").ToList();
        if (ask.Count == 0 && account == null) { _ticketList.Clear(); ShowTicketButton(); return; }
        _ticketBusy = true;
        _ticketAt = DateTime.UtcNow;
        var gen = _ticketGen;
        try
        {
            var list = await ReportService.MyTicketsAsync(_cfg.SupportUrl, account, ask);
            if (account != TicketAccount || gen != _ticketGen) return;   // anderes Konto oder überholt: Ergebnis verwerfen
            ApplyTickets(list);
            if (_ticketNew.Count > 0 && _u.ChatFlash) TaskbarFlash.Start(this);
        }
        catch (Exception ex) { Services.Log.Write("tickets: " + ex.Message); }
        finally
        {
            _ticketBusy = false;
            if (account != TicketAccount || gen != _ticketGen) _ = CheckTicketsAsync(true);   // währenddessen geändert: gleich nochmal
        }
    }

    /// <summary>Neue Ticketliste übernehmen. „Gelesen“ setzt nur <see cref="ShowMyTickets"/>.</summary>
    private void ApplyTickets(List<ReportService.TicketView> list)
    {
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
    }

    private void ShowTicketButton()
    {
        if (!IsInitialized) return;
        var first = _ticketNew.Values.FirstOrDefault();
        SideTicketButton.Visibility = first != null ? Visibility.Visible : Visibility.Collapsed;
        if (first != null) SideTicketText.Text = (_ticketNew.Count > 1 ? Loc.T("tk_new_many", _ticketNew.Count) : Loc.T("tk_new")).ToUpper(UiCulture);
        // Nur offene Tickets zählen: erledigte bleiben über „Problem melden“ → „Meine Tickets“ erreichbar
        var open = _ticketList.Count(t => t.Status != "closed");
        SideMyTicketsButton.Visibility = open > 0 && first == null ? Visibility.Visible : Visibility.Collapsed;
        SideMyTicketsText.Text = Loc.T("tk_mine_btn", open).ToUpper(UiCulture);
    }

    private void SideTicket_Click(object sender, RoutedEventArgs e) => ShowMyTickets();

    /// <summary>„Meine Tickets“: jede Meldung mit Stand, eigenem Text und Antwort. Öffnen markiert alle Antworten als gelesen.</summary>
    private void ShowMyTickets()
    {
        // Wird beim Tippen neu gezeichnet: Feld und Schreibmarke merken
        var typing = TicketsOpen ? _ticketBoxes.FirstOrDefault(b => b.Value.IsKeyboardFocused) : default;
        var (caret, selected) = (typing.Value?.SelectionStart ?? 0, typing.Value?.SelectionLength ?? 0);
        _ticketBoxes.Clear();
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
                Child = new TextBlock { Text = Loc.T("tk_status_" + (t.Status is "new" or "open" or "answered" or "closed" ? t.Status : "open")), FontSize = 13, FontWeight = FontWeights.Bold }
            };
            DockPanel.SetDock(badge, Dock.Right);
            head.Children.Add(badge);
            head.Children.Add(new TextBlock
            {
                Text = $"{t.Ticket}  ·  {Loc.T("rep_cat_" + t.Category)}  ·  {Local(t.Created)}" + (isNew ? "  ·  " + Loc.T("tk_unread") : ""),
                FontWeight = FontWeights.Bold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
            });
            card.Children.Add(head);
            card.Children.Add(new TextBlock { Text = Loc.T("tk_yours"), FontSize = 13, Opacity = 0.6, Margin = new Thickness(0, 2, 0, 2) });
            card.Children.Add(new TextBox
            {
                Text = t.Description, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)), Padding = new Thickness(0), MaxHeight = 160,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            });
            var messages = t.Messages;
            if (messages is { Count: > 0 })
            {
                foreach (var m in messages) card.Children.Add(TicketBubble(Loc.T(m.Team ? "tk_reply" : "tk_reply_you", Local(m.At)), m.Text, m.Team));
            }
            else if (t.Answer != "") card.Children.Add(TicketBubble(Loc.T("tk_reply", Local(t.Answered)), t.Answer, true));
            if (messages is { Count: > 0 } ? !messages[^1].Team : t.Answer == "")
                card.Children.Add(new TextBlock { Text = Loc.T("tk_waiting"), FontSize = 14, Opacity = 0.6, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
            AddTicketActions(card, t);
            list.Children.Add(new Border
            {
                Child = card, Margin = new Thickness(0, 0, 0, 12), Padding = new Thickness(16, 12, 16, 12), CornerRadius = new CornerRadius(8),
                Background = (Brush)FindResource("ButtonBrush"),
                BorderBrush = isNew ? new SolidColorBrush(Color.FromArgb(0x99, 0x3C, 0xC8, 0x7A)) : (Brush)FindResource("LineBrush"), BorderThickness = new Thickness(1)
            });
        }
        var head2 = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var close = new Button { Content = Loc.T("btn_close").ToUpper(UiCulture), Padding = new Thickness(14, 6, 14, 6) };
        close.Click += (_, _) => CloseProfileEditor();
        var report = new Button { Content = Loc.T("btn_report").ToUpper(UiCulture), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
        report.Click += (_, _) => { CloseProfileEditor(); OpenReport(""); };
        DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(report, Dock.Right);
        head2.Children.Add(close); head2.Children.Add(report);
        head2.Children.Add(new TextBlock { Text = Loc.T("tk_mine").ToUpper(UiCulture), FontSize = 18, FontWeight = FontWeights.Black, VerticalAlignment = VerticalAlignment.Center });
        var root = new DockPanel();
        DockPanel.SetDock(head2, Dock.Top);
        root.Children.Add(head2);
        if (TicketAccount == null)
        {
            var hint = new TextBlock { Text = Loc.T("tk_mine_noacc"), FontSize = 14, Opacity = 0.65, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(hint, Dock.Top);
            root.Children.Add(hint);
        }
        var offset = TicketsOpen ? _ticketScroll?.VerticalOffset ?? 0 : 0;   // beim Neuzeichnen an der Stelle bleiben
        _ticketScroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(300, ContentRoot.ActualHeight - 200) };
        _ticketScroll.ScrollToVerticalOffset(offset);
        root.Children.Add(_ticketScroll);
        CloseProfileEditor();
        ShowOverlay(root, Math.Min(820, Math.Max(560, ContentRoot.ActualWidth - 80)), false);
        _ticketOverlay = _pe;
        if (typing.Key != null && _ticketBoxes.TryGetValue(typing.Key, out var again))
        {
            _pe?.UpdateLayout();
            again.Focus();
            again.Select(caret, selected);
        }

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

    private bool TicketsOpen => _pe != null && _pe == _ticketOverlay;

    private static Border TicketBubble(string title, string text, bool team)
    {
        var box = new StackPanel();
        box.Children.Add(new TextBlock { Text = title, FontSize = 13, Opacity = 0.7, Margin = new Thickness(0, 0, 0, 3) });
        box.Children.Add(new TextBox
        {
            Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Foreground = Brushes.White, Padding = new Thickness(0)
        });
        // Team grün, eigene Nachricht neutral
        return new Border
        {
            Child = box, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(12, 8, 12, 10), CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(team ? Color.FromArgb(0x22, 0x3C, 0xC8, 0x7A) : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(team ? Color.FromArgb(0x55, 0x3C, 0xC8, 0x7A) : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1)
        };
    }

    /// <summary>Knopfzeile („Antworten“, „Problem gelöst“) und darunter das Antwortfeld.</summary>
    private void AddTicketActions(StackPanel card, ReportService.TicketView t)
    {
        var id = t.Ticket;
        var row = new WrapPanel();
        card.Children.Add(row);
        // Antworten nur, wenn die Support-Seite den Verlauf liefert
        if (t.Messages != null)
        {
            var open = _ticketDraft.ContainsKey(id);
            var sending = _ticketSending.Contains(id);
            var answer = new Button { Content = Loc.T("tk_reply_btn").ToUpper(UiCulture), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 10, 8, 0), Visibility = open ? Visibility.Collapsed : Visibility.Visible };
            row.Children.Add(answer);
            var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Visibility = open ? Visibility.Visible : Visibility.Collapsed };
            if (t.Status == "closed")
                panel.Children.Add(new TextBlock { Text = Loc.T("tk_reply_reopen"), FontSize = 14, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            var box = new TextBox
            {
                Text = _ticketDraft.GetValueOrDefault(id, ""), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 4000,
                MinHeight = 70, MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsReadOnly = sending
            };
            AutomationProperties.SetName(box, $"{Loc.T("tk_reply_btn")} {id}");
            panel.Children.Add(box);
            _ticketBoxes[id] = box;
            if (_ticketError.TryGetValue(id, out var error))
                panel.Children.Add(new TextBlock { Text = Loc.T(error), FontSize = 14, Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
            var buttons = new WrapPanel();
            var send = new Button { Content = Loc.T("tk_reply_send").ToUpper(UiCulture), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 8, 8, 0), IsEnabled = !sending && ReportService.ReplyLongEnough(box.Text) };
            var cancel = new Button { Content = Loc.T("pfe_cancel").ToUpper(UiCulture), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 8, 0, 0), IsEnabled = !sending };
            buttons.Children.Add(send); buttons.Children.Add(cancel);
            panel.Children.Add(buttons);
            card.Children.Add(panel);

            answer.Click += (_, _) =>
            {
                _ticketDraft[id] = box.Text;
                answer.Visibility = Visibility.Collapsed; panel.Visibility = Visibility.Visible;
                panel.UpdateLayout();
                box.Focus();
            };
            box.TextChanged += (_, _) =>
            {
                if (panel.Visibility != Visibility.Visible) return;
                _ticketDraft[id] = box.Text;
                send.IsEnabled = !_ticketSending.Contains(id) && ReportService.ReplyLongEnough(box.Text);
            };
            cancel.Click += (_, _) =>
            {
                panel.Visibility = Visibility.Collapsed; answer.Visibility = Visibility.Visible;
                box.Text = "";
                _ticketDraft.Remove(id); _ticketError.Remove(id);
            };
            send.Click += async (_, _) =>
            {
                send.IsEnabled = cancel.IsEnabled = false; box.IsReadOnly = true;
                await ReplyTicketAsync(id, box.Text);
            };
        }
        if (t.Status != "closed")
        {
            // „Problem gelöst“: schließt das Ticket auch im Support-Backend
            var solved = new Button { Content = Loc.T("tk_solved").ToUpper(UiCulture), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 10, 0, 0), ToolTip = Loc.T("tk_solved_tip") };
            solved.Click += async (_, _) => { solved.IsEnabled = false; await CloseTicketAsync(id); };
            row.Children.Add(solved);
        }
    }

    private async Task ReplyTicketAsync(string id, string text)
    {
        if (!_ticketSending.Add(id)) return;
        _ticketError.Remove(id);
        var account = TicketAccount;
        var reset = _ticketResets;
        _ticketGen++;
        try
        {
            var list = await ReportService.ReplyAsync(_cfg.SupportUrl, account, _u.Tickets.Where(t => t.Code != ""), id, text.Replace("\r\n", "\n").Trim());
            if (reset != _ticketResets || account != TicketAccount) return;   // inzwischen anderes Konto: nichts übernehmen
            _ticketGen++;
            _ticketDraft.Remove(id);
            ApplyTickets(list);
        }
        catch (Exception ex)
        {
            Services.Log.Write("tickets reply: " + ex.Message);
            if (reset == _ticketResets) _ticketError[id] = ex.Message == "limit" ? "tk_reply_limit" : "tk_reply_fail";
        }
        finally
        {
            _ticketSending.Remove(id);
            if (TicketsOpen) ShowMyTickets();   // nur neu zeichnen, wenn die Ansicht noch offen ist
        }
    }

    private void SideMyTickets_Click(object sender, RoutedEventArgs e) => ShowMyTickets();

    private async Task CloseTicketAsync(string id)
    {
        var account = TicketAccount;
        var reset = _ticketResets;
        _ticketGen++;
        try
        {
            var list = await ReportService.MyTicketsAsync(_cfg.SupportUrl, account, _u.Tickets.Where(t => t.Code != ""), id);
            if (reset != _ticketResets || account != TicketAccount) return;   // inzwischen anderes Konto: Liste nicht übernehmen
            _ticketGen++;
            ApplyTickets(list);
            if (TicketsOpen) ShowMyTickets();
        }
        catch (Exception ex)
        {
            Services.Log.Write("tickets close: " + ex.Message);
            Dlg.Show(this, Loc.T("tk_solved_fail"), Loc.T("tk_mine"), MessageBoxButton.OK, MessageBoxImage.Warning);
            if (TicketsOpen) ShowMyTickets();
        }
    }

    private static string Local(string utc) =>
        DateTime.TryParse(utc, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var d)
            ? Dates.Stamp(d.ToLocalTime()) : "";
}
