using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>„Problem melden“: Kategorie, Beschreibung, optional Kontakt, Protokoll und Diagnose – mit Vorschau vor dem Senden.</summary>
public partial class ReportWindow : Window
{
    private readonly string _supportUrl, _server, _system;
    private readonly ReportService.TicketAccount? _account;
    private string? _diagnostics;   // einmal ausgeführt, dann wiederverwendet
    /// <summary>Ticket wurde dem Spielkonto zugeordnet (dann im Launcher unter „Meine Tickets“).</summary>
    private bool Linked { get; set; }
    /// <summary>Der Spieler will statt einer neuen Meldung seine Tickets sehen.</summary>
    public bool WantsMyTickets { get; private set; }
    private bool _sending, _closed;   // beim Senden nicht schließen, sonst gehen Ticketnummer und Code verloren

    private void MyTickets_Click(object sender, RoutedEventArgs e) { if (_sending) return; WantsMyTickets = true; Close(); }

    public ReportWindow(Window owner, string supportUrl, string server, string system, string preset = "", ReportService.TicketAccount? account = null, int myTickets = 0)
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height - 16;
        Closing += (_, e) => { if (_sending) e.Cancel = true; };
        Closed += (_, _) => _closed = true;
        // Link zu „Meine Tickets“, auch wenn alle erledigt sind (der Knopf in der Seitenleiste zeigt nur offene)
        MyTicketsLink.Visibility = myTickets > 0 ? Visibility.Visible : Visibility.Collapsed;
        MyTicketsLink.Content = Loc.T("tk_mine_btn", myTickets);
        _account = account;
        AccountBox.Visibility = account != null ? Visibility.Visible : Visibility.Collapsed;
        if (account != null) AccountBox.Content = Loc.T("rep_link_account", account.Name);
        SourceInitialized += (_, _) => { if (WindowFrame.Apply(this)) FrameBorder.BorderThickness = new Thickness(0); };
        Owner = owner;
        WindowFrame.KeepInWorkArea(this);   // wächst z. B. noch, wenn die häufigen Fragen geladen sind
        _supportUrl = supportUrl; _server = server; _system = system;
        foreach (var c in ReportService.Categories)
        {
            var rb = new RadioButton
            {
                Content = Loc.T("rep_cat_" + c), Tag = c, GroupName = "repcat", Style = (Style)FindResource("LangChip"), IsChecked = c == "other",
                Margin = new Thickness(0, 0, 8, 8), HorizontalAlignment = HorizontalAlignment.Stretch
            };
            rb.Checked += (_, _) => RenderFaq();
            CategoryPanel.Children.Add(rb);
        }
        Loaded += async (_, _) =>
        {
            try { _faq = await FaqService.LoadAsync(_supportUrl); RenderFaq(); }
            catch (Exception ex) { Log.Write("faq: " + ex.Message); }
        };
        DiagBox.IsEnabled = server != "";
        if (server == "") DiagBox.IsChecked = false;
        if (preset != "") { DescBox.Text = preset; DescBox.CaretIndex = DescBox.Text.Length; }
        Loaded += (_, _) => DescBox.Focus();
    }

    /// <summary>Nach erfolgreichem Senden: Ticketnummer und Code (für Antworten im Launcher).</summary>
    public ReportService.Result? Sent { get; private set; }

    private List<FaqService.Item> _faq = new();

    /// <summary>Häufige Fragen zur gewählten Kategorie: Frage anklicken zeigt die Antwort.</summary>
    private void RenderFaq()
    {
        if (!IsInitialized) return;
        FaqHost.Children.Clear();
        var items = _faq.Where(f => f.Category == Category).Take(8).ToList();
        FaqBox.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var f in items)
        {
            var answer = new TextBlock { Text = f.Answer, TextWrapping = TextWrapping.Wrap, FontSize = 14, Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush"), Margin = new Thickness(16, 2, 0, 8), Visibility = Visibility.Collapsed };
            var arrow = new System.Windows.Documents.Run("▸ ");
            var q = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 15, FontWeight = FontWeights.SemiBold, Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 3, 0, 3) };
            q.Inlines.Add(arrow);
            q.Inlines.Add(new System.Windows.Documents.Run(f.Question));
            q.MouseLeftButtonUp += (_, _) =>
            {
                var open = answer.Visibility != Visibility.Visible;
                answer.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                arrow.Text = open ? "▾ " : "▸ ";
            };
            FaqHost.Children.Add(q);
            FaqHost.Children.Add(answer);
        }
    }

    private string Category => CategoryPanel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string ?? "other";

    private void State(string text)
    {
        StateText.Text = text;
        StateText.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task<ReportService.Report?> BuildAsync()
    {
        var desc = DescBox.Text.Trim();
        var contact = ContactBox.Text.Trim();
        if (new System.Globalization.StringInfo(string.Concat(desc.Where(c => !char.IsControl(c)))).LengthInTextElements < 10) { State(Loc.T("rep_err_desc")); return null; }
        var notify = NotifyBox.IsChecked == true;
        if (notify && !Regex.IsMatch(contact, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) { State(Loc.T("rep_err_contact")); return null; }

        var diag = "";
        if (DiagBox.IsChecked == true && _server != "")
        {
            if (_diagnostics == null)
            {
                State(Loc.T("rep_diag_running"));
                var lines = new List<string>();
                try { await ServerDiagnostics.RunAsync(_server, l => { lock (lines) lines.Add(l); }); }
                catch (Exception ex) { lines.Add("✘ " + ex.Message); }
                lock (lines) _diagnostics = ReportService.Anonymize(string.Join("\n", lines));
            }
            diag = _diagnostics;
        }
        State("");
        return new ReportService.Report(Category, desc, contact, notify, _system, diag, LogBox.IsChecked == true ? ReportService.ReadLog() : "");
    }

    private async void Preview_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true);
        try
        {
            var r = await BuildAsync();
            if (r != null) Dlg.Show(this, ReportService.Preview(r), Loc.T("rep_preview_title"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally { SetBusy(false); }
    }

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        if (ConsentBox.IsChecked != true) { State(Loc.T("rep_err_consent")); return; }
        SetBusy(true);
        try
        {
            var r = await BuildAsync();
            if (r == null || _closed) return;   // während der Diagnose abgebrochen: nichts senden
            State(Loc.T("rep_sending"));
            SetSending(true);
            var res = await ReportService.SendAsync(_supportUrl, r, AccountBox.IsChecked == true ? _account : null);
            SetSending(false);
            Linked = AccountBox.IsChecked == true && _account != null;
            Sent = res;
            try { Clipboard.SetText($"{res.Ticket}  {res.Code}"); } catch { }
            State("");
            if (Linked)
                Dlg.Show(this, Loc.T("rep_done_linked", res.Ticket, res.Code), Loc.T("rep_done_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            else if (Dlg.Show(this, Loc.T("rep_done", res.Ticket, res.Code), Loc.T("rep_done_title"), MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                try { Process.Start(new ProcessStartInfo(res.StatusUrl) { UseShellExecute = true }); } catch { }
            if (!_closed) DialogResult = true;
        }
        catch (Exception ex)
        {
            Services.Log.Write("report: " + ex.Message);
            State(Loc.T("rep_err_send", ex.Message));
        }
        finally { SetSending(false); if (IsLoaded) SetBusy(false); }
    }

    private void SetSending(bool sending)
    {
        _sending = sending;
        CancelButton.IsEnabled = !sending;
    }

    private void SetBusy(bool busy)
    {
        SendButton.IsEnabled = PreviewButton.IsEnabled = !busy;
        Cursor = busy ? System.Windows.Input.Cursors.Wait : null;
    }

    private void Privacy_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(_supportUrl.TrimEnd('/') + "/privacy.php?lang=" + Loc.Lang) { UseShellExecute = true }); } catch { }
    }
}
