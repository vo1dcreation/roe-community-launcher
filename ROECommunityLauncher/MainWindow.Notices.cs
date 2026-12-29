using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Hinweisbereich der Spielen-Seite: ein Kasten mit höchstens drei Zeilen nach Priorität (Rest auf Klick), dazu die
/// Karten der Support-Seite und der Hinweis „Spiel nicht verbunden“. Jede Zeile blendet sich selbst ein oder aus;
/// ArrangeNotices ordnet und begrenzt nur die Hüllen darum.
/// </summary>
public partial class MainWindow
{
    private bool _noticesExpanded;                    // gilt für die Sitzung
    private bool _tourUrgent, _hoursRunning;
    private NoticeKind _card1Kind = NoticeKind.Card, _card2Kind = NoticeKind.Card;
    private NoticeKind _eventKind = NoticeKind.Event;

    private readonly DispatcherTimer _cardTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private CardFeed? _cardFeed;
    private DateTime _cardsAt = DateTime.MinValue;
    private bool _cardsLoading;
    private readonly Dictionary<string, ImageSource?> _cardImages = new();

    private bool _connectionProblem, _connectionDismissed;

    private void ArrangeNotices()
    {
        if (!IsInitialized) return;
        var rows = new (Border Slot, Border Row, NoticeKind Kind)[]
        {
            (ConnectionSlot, ConnectionBanner, NoticeKind.Connection),
            (CardSlot1, CardBanner1, _card1Kind),
            (CardSlot2, CardBanner2, _card2Kind),
            (TourSlot, TourBanner, _tourUrgent ? NoticeKind.TourUrgent : NoticeKind.Tour),
            (HoursSlot, HoursBanner, _hoursRunning ? NoticeKind.HoursRunning : NoticeKind.HoursUpcoming),
            (EventSlot, EventBanner, _eventKind),
            (NewsSlot, NewsBanner, NoticeKind.News)
        };
        var (order, hidden) = Notices.Arrange(rows.Select(r => (r.Kind, r.Row.Visibility == Visibility.Visible)).ToList(), _noticesExpanded);
        for (var i = 0; i < rows.Length; i++)
            if (!order.Contains(i)) rows[i].Slot.Visibility = Visibility.Collapsed;
        for (var pos = 0; pos < order.Count; pos++)
        {
            var slot = rows[order[pos]].Slot;
            if (NoticeList.Children.IndexOf(slot) != pos)   // nur bei Änderung umhängen (Tastaturfokus)
            {
                NoticeList.Children.Remove(slot);
                NoticeList.Children.Insert(pos, slot);
            }
            slot.BorderThickness = new Thickness(0, pos == 0 ? 0 : 1, 0, 0);
            slot.Visibility = Visibility.Visible;
        }
        var more = hidden > 0 || (_noticesExpanded && order.Count > Notices.MaxRows);
        NoticeMore.Visibility = more ? Visibility.Visible : Visibility.Collapsed;
        if (more) NoticeMore.Content = _noticesExpanded ? Loc.T("notice_less") : Loc.T("notice_more", hidden);
        NoticeArea.Visibility = order.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void NoticeMore_Click(object sender, RoutedEventArgs e)
    {
        _noticesExpanded = !_noticesExpanded;
        ArrangeNotices();
    }

    /// <summary>Eine kompakte Zeile: Kennzeichnung, Titel mit gedämpftem Zusatz, Countdown, Knöpfe.</summary>
    private Grid NoticeRow(string chip, Brush chipBrush, string title, string detail, Brush? detailBrush, string countdown,
        FrameworkElement? thumb, params FrameworkElement[] buttons)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "NoticeChip" });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        void Put(FrameworkElement el, int column) { Grid.SetColumn(el, column); grid.Children.Add(el); }

        Put(new Border
        {
            Style = (Style)FindResource("Chip"), Background = chipBrush, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 14, 0),
            Child = new TextBlock { Text = chip, FontSize = 13, FontWeight = FontWeights.ExtraBold,HorizontalAlignment = HorizontalAlignment.Center, Foreground = (Brush)FindResource("InkBrush") }
        }, 0);
        if (thumb != null) Put(thumb, 1);
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 17, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = detail == "" ? title : title + "\n" + detail };
        text.Inlines.Add(new Run(title) { FontWeight = FontWeights.Bold });
        if (detail != "") text.Inlines.Add(new Run("   " + detail) { FontSize = 15, Foreground = detailBrush ?? (Brush)FindResource("MutedBrush") });
        Put(text, 2);
        Put(new TextBlock { FontSize = 15,FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("OrangeBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) }, 3);
        SetCountdown(grid, countdown);
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in buttons) panel.Children.Add(b);
        Put(panel, 4);
        return grid;
    }

    /// <summary>Nur den Countdown einer Zeile ändern (Knöpfe und Tastaturfokus bleiben).</summary>
    private static void SetCountdown(Grid row, string countdown)
    {
        var block = row.Children.OfType<TextBlock>().First(t => Grid.GetColumn(t) == 3);
        block.Text = countdown;
        block.Visibility = countdown != "" ? Visibility.Visible : Visibility.Collapsed;
    }

    private Button NoticeButton(string text, bool primary = false)
    {
        var b = new Button { Content = text, Height = 30, Padding = new Thickness(12, 0, 12, 0), Background = Frozen(0x22, 0x2B, 0x36), FontSize = 14, Margin = new Thickness(8, 0, 0, 0) };
        if (primary) b.Style = (Style)FindResource("PrimaryButton");
        return b;
    }

    private Button NoticeClose(Action close)
    {
        var b = new Button
        {
            Height = 30, Padding = new Thickness(10, 0, 10, 0), Background = Frozen(0x22, 0x2B, 0x36), Margin = new Thickness(8, 0, 0, 0), ToolTip = Loc.T("card_dismiss"),
            Content = new TextBlock { Text = "\uf00d", Style = (Style)FindResource("Icon"), FontSize = 13, Margin = new Thickness(0) }
        };
        System.Windows.Automation.AutomationProperties.SetName(b, Loc.T("card_dismiss"));
        b.Click += (_, _) => close();
        return b;
    }

    // ---------- Karten der Support-Seite ----------

    private void InitCards()
    {
        Loc.Changed += RenderCards;
        Closed += (_, _) => Loc.Changed -= RenderCards;
        Loc.Changed += RenderConnectionNotice;
        Closed += (_, _) => Loc.Changed -= RenderConnectionNotice;
        // Im Spiel nichts tun; nach dem Spielende baut PlayAsync die Zeilen einmal neu auf
        _cardTimer.Tick += async (_, _) => { if (_gameRunning) return; RenderCards(); await RefreshCardsAsync(); };
        _cardTimer.Start();
        Activated += (_, _) => RenderCards();   // im Spiel ruht der Takt: beim Zurückkehren sofort der richtige Stand
        OnReady(async () =>
        {
            if (ReportService.Community(_cfg.SupportUrl)) _cardFeed = CardService.LoadCache();
            RenderCards();
            RenderHours();
            await RefreshCardsAsync();
        });
    }

    /// <summary>Alle 2 Minuten, nur solange die Spielen-Seite zu sehen ist und kein Spiel läuft.</summary>
    private async Task RefreshCardsAsync()
    {
        if (_cardsLoading || _gameRunning || !IsVisible || WindowState == WindowState.Minimized || PlayPage.Visibility != Visibility.Visible) return;
        if (!ReportService.Community(_cfg.SupportUrl) || SupportGate.Closed || DateTime.UtcNow - _cardsAt < TimeSpan.FromSeconds(119)) return;
        _cardsLoading = true;
        try
        {
            _cardsAt = DateTime.UtcNow;
            var feed = await CardService.LoadAsync(_cfg.SupportUrl!);
            if (feed == null) return;
            _cardFeed = feed;
            RenderCards();
            RenderHours();
        }
        finally { _cardsLoading = false; }
    }

    private void RenderCards()
    {
        if (!IsInitialized) return;
        var cards = _cardFeed != null && ReportService.Community(_cfg.SupportUrl)
            ? CardService.Active(_cardFeed.Cards, DateTimeOffset.UtcNow, _u.DismissedCards) : new List<Card>();
        _card1Kind = RenderCard(CardBanner1, cards.ElementAtOrDefault(0));
        _card2Kind = RenderCard(CardBanner2, cards.ElementAtOrDefault(1));
        ArrangeNotices();
        if (!_gameRunning)
            foreach (var c in cards.Where(x => x.Image != "" && !_cardImages.ContainsKey(x.Image)))
                _ = LoadCardImageAsync(c.Image);
    }

    private NoticeKind RenderCard(Border row, Card? c)
    {
        row.Visibility = c != null ? Visibility.Visible : Visibility.Collapsed;
        if (c == null) { row.Child = null; return NoticeKind.Card; }
        var now = DateTimeOffset.UtcNow;
        var kind = c.Type == "maintenance" ? NoticeKind.Maintenance : NoticeKind.Card;
        var countdown = c.At is { } at && at > now ? Countdown(at - now) : "";
        var img = _cardImages.GetValueOrDefault(c.Image);
        var key = CardService.RowKey(c, Loc.Lang, img != null);
        if (row.Child is Grid old && row.Tag as string == key) { SetCountdown(old, countdown); return kind; }
        row.Tag = key;
        var buttons = new List<FrameworkElement>();
        if (CardService.LinkAllowed(c.Link))
        {
            var open = NoticeButton(c.ButtonText != "" ? c.ButtonText : Loc.T("news_open"));
            open.ToolTip = c.Link;
            open.Click += (_, _) => OpenUrl(c.Link);
            buttons.Add(open);
        }
        if (c.Type != "maintenance")
            buttons.Add(NoticeClose(() =>
            {
                CardService.Dismiss(_u.DismissedCards, c.Id);
                SettingsService.Save(_u);
                RenderCards();
            }));

        FrameworkElement? thumb = null;
        if (img != null)
        {
            var box = new Border { Width = 54, Height = 30, Margin = new Thickness(0, 0, 10, 0), Child = new Image { Source = img, Stretch = Stretch.UniformToFill, FlowDirection = FlowDirection.LeftToRight } };
            Ui.SetClip(box, 3);
            thumb = box;
        }
        row.Child = NoticeRow(Loc.T("news_type_" + c.Type), NewsBrush(c.Type), c.TitleText, c.BodyText, null, countdown, thumb, buttons.ToArray());
        return kind;
    }

    private async Task LoadCardImageAsync(string source)
    {
        _cardImages[source] = null;   // nur einmal laden
        var img = await CardService.LoadImageAsync(source, _cfg.SupportUrl!);
        if (img == null) return;
        _cardImages[source] = img;
        RenderCards();
    }

    // ---------- Spiel läuft, aber ohne Verbindung ----------

    /// <summary>Von PlayService: true = nach 3 Minuten keine Verbindung, false = verbunden oder Spiel beendet.</summary>
    private void ShowConnectionProblem(bool problem)
    {
        if (problem && !_connectionProblem) AddLog(Loc.T("conn_problem"));
        _connectionProblem = problem;
        RenderConnectionNotice();
    }

    private void RenderConnectionNotice()
    {
        if (!IsInitialized) return;
        var show = _connectionProblem && !_connectionDismissed;
        ConnectionBanner.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show)
        {
            var diag = NoticeButton(Loc.T("btn_diag"), primary: true);
            diag.Click += Diagnose_Click;
            ConnectionBanner.Child = NoticeRow(Loc.T("conn_chip"), BadBrush, Loc.T("conn_problem"), "", null, "", null,
                diag, NoticeClose(() => { _connectionDismissed = true; RenderConnectionNotice(); }));
        }
        else ConnectionBanner.Child = null;
        ArrangeNotices();
    }
}
