using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Matchmaking-Zeiten des ausgewählten Servers (aus den Live-Daten): Leiste auf der Spielen-Seite und Karte auf der
/// Matches-Seite. Ob eine Zeit läuft, wird aus der Uhr berechnet, damit es ohne neue Antwort umschaltet.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _hoursTimer = new() { Interval = TimeSpan.FromSeconds(30) };

    private bool _hoursDetails;   // Karte auf der Matches-Seite aufgeklappt (gilt für die Sitzung)

    private DateTimeOffset? _hoursFrom;   // Beginn der Zeit in der Leiste: ein News-Event mit gleichem Beginn nicht doppelt anzeigen

    private void InitHours()
    {
        _hoursTimer.Tick += (_, _) => { if (IsVisible) RenderHours(); };
        _hoursTimer.Start();
        Loc.Changed += RenderHours;
        Closed += (_, _) => Loc.Changed -= RenderHours;
    }

    private void RenderHours()
    {
        if (!IsInitialized) return;
        var now = DateTimeOffset.UtcNow;
        var hours = EffectiveHours().Where(h => h.Current(now) != null || h.Next(now) != null).ToList();
        RenderHoursBanner(hours, now);
        ArrangeNotices();
        RenderHoursCard(hours, now);
    }

    /// <summary>Die Zeiten der Support-Seite (nur für roe-os.de) ersetzen die der Server-Antwort.</summary>
    private IEnumerable<MatchHours> EffectiveHours()
    {
        var direct = _liveState?.Hours ?? new List<MatchHours>();
        if (_cardFeed?.HoursAt(DateTime.UtcNow) is not { } cards || !ReportService.Community(_cfg.SupportUrl)) return direct;
        var b = LeaderboardService.Base(SelectedServer?.Address);
        return b != null && new Uri(b).Host == "roe-os.de" ? MatchHours.WithSearchingFrom(cards, direct) : direct;
    }

    // Arabisch: lateinische Namen mit LRM einrahmen, damit Klammern und Wortfolge nicht umsortiert werden
    private static string HoursLtr(string s) => Loc.I.Flow == FlowDirection.RightToLeft ? "\u200E" + s + "\u200E" : s;
    private static string HoursJoin(IEnumerable<string> parts) =>
        string.Join(Loc.I.Flow == FlowDirection.RightToLeft ? "\u200F · " : " · ", parts.Where(p => p != ""));

    /// <summary>Was alle spielen, z. B. „Squad FPP (EU)“.</summary>
    private static string HoursWhat(MatchHours h, DateTimeOffset now) =>
        HoursName(h, h.Current(now) != null ? h.QueueAt(now) : h.ComingQueue());

    private static string HoursName(MatchHours h, string queue)
    {
        var region = h.Region != "" ? $"({h.Region})" : "";
        if (queue != "") return HoursLtr(region != "" ? queue + " " + region : queue);
        return region != "" ? Loc.T("mh_one") + " " + HoursLtr(region) : Loc.T("mh_one");
    }

    /// <summary>Der nächste Wechsel in der laufenden Zeit, z. B. „ab 21:30 Squad TPP“.</summary>
    private static string HoursSwitch(MatchHours h, DateTimeOffset now, string format = "HH:mm") =>
        h.NextSwitch(now) is { } v ? Loc.T("mh_switch", HoursLtr(v.Queue), v.At.ToLocalTime().ToString(format)) : "";

    // Laufende zuerst, dann nach dem nächsten Beginn: für Leiste und Karte gleich
    private static List<MatchHours> HoursSorted(List<MatchHours> hours, DateTimeOffset now) =>
        hours.OrderBy(h => h.Current(now) == null).ThenBy(h => (h.Current(now) ?? h.Next(now))!.Value.From).ToList();

    // Server nicht erreichbar: die Zahl der Suchenden wäre veraltet
    private string HoursFill(MatchHours h) => h.Players > 0 && _liveAvailable != false ? Loc.T("mh_fill", h.Searching, h.Players) : "";

    private void RenderHoursBanner(List<MatchHours> hours, DateTimeOffset now)
    {
        // Eine laufende Zeit gewinnt, sonst die früheste in den nächsten 24 Stunden
        var h = HoursSorted(hours, now).FirstOrDefault(x => x.Current(now) != null || x.Next(now) is { } n && n.From - now <= TimeSpan.FromHours(24));
        HoursBanner.Visibility = h != null ? Visibility.Visible : Visibility.Collapsed;
        var from = (h?.Current(now) ?? h?.Next(now))?.From;
        if (from != _hoursFrom) { _hoursFrom = from; RenderEvent(); }
        if (h == null) { HoursBanner.Child = null; return; }
        var current = h.Current(now);
        _hoursRunning = current != null;

        var details = NoticeButton(Loc.T("mh_details"));
        details.Click += async (_, _) => { ShowPage("live"); await RefreshLiveAsync(true); };
        var countdown = current == null && h.Next(now) is { } next ? Countdown(next.From - now) : "";
        var title = Loc.T(current != null ? "mh_now" : "mh_next", HoursWhat(h, now));
        var line = current is { } c ? HoursJoin(new[] { Loc.T("ev_until", EventTime(c.Until)), HoursSwitch(h, now), HoursFill(h) }) : EventTime(h.Next(now)!.Value.From);
        HoursBanner.Child = NoticeRow(Loc.T("mh_chip"), current != null ? OkBrush : (Brush)FindResource("OrangeBrush"), title, line, null, countdown, null, details);
    }

    private void HoursDetails_Click(object sender, RoutedEventArgs e)
    {
        _hoursDetails = !_hoursDetails;
        RenderHours();
    }

    // Der Kopf mit dem Umschalter steht im XAML und bleibt beim Neuaufbau stehen (Fokus)
    private void RenderHoursCard(List<MatchHours> hours, DateTimeOffset now)
    {
        LiveHours.Visibility = hours.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        LiveHoursBody.Children.Clear();
        if (hours.Count == 0) return;
        LiveHoursToggle.Content = Loc.T(_hoursDetails ? "mh_less" : "mh_details");
        var sorted = HoursSorted(hours, now);
        foreach (var h in sorted)
        {
            if (h.Current(now) is not { } c) continue;
            var state = HoursJoin(new[] { Loc.T("mh_now", HoursWhat(h, now)), Loc.T("ev_until", HoursTime(c.Until, now)), HoursSwitch(h, now, "HH:mm"), HoursFill(h) });
            LiveHoursBody.Children.Add(new TextBlock { Text = state, FontWeight = FontWeights.Bold, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        }
        foreach (var (h, from, until) in MatchHours.Schedule(hours, now))
        {
            var row = new Grid { Margin = new Thickness(0, 5, 0, 0) };
            foreach (var width in new[] { new GridLength(250), new GridLength(1, GridUnitType.Star), GridLength.Auto })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            var end = until - from < TimeSpan.FromDays(1) ? until.ToLocalTime().ToString("HH:mm") : HoursDate(until) + " · " + until.ToLocalTime().ToString("HH:mm");
            var cells = new[]
            {
                new TextBlock { Text = $"{HoursDate(from)} · {from.ToLocalTime():HH:mm} – {end}" },
                new TextBlock { Text = HoursName(h, h.ComingQueue()), FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 0, 12, 0) },
                new TextBlock { Text = Countdown(from - now), Foreground = (Brush)FindResource("MutedBrush") }
            };
            for (var i = 0; i < cells.Length; i++)
            {
                cells[i].FontSize = 12;
                cells[i].TextTrimming = TextTrimming.CharacterEllipsis;
                Grid.SetColumn(cells[i], i);
                row.Children.Add(cells[i]);
            }
            LiveHoursBody.Children.Add(row);
        }

        // Zugeklappt nur der Hinweis „geschlossen“, und nur wenn er bald oder jetzt gilt
        var shown = _hoursDetails ? sorted
            : sorted.Where(h => h.Current(now) != null || h.Next(now) is { } n && n.From - now <= TimeSpan.FromHours(24)).ToList();
        var notes = shown.Select(h => HoursNotes(h)).ToList();
        for (var i = _hoursDetails ? 0 : 4; i < 5 && notes.Count > 0; i++)
        {
            if (notes.All(n => n[i] == notes[0][i])) AddNote(notes[0][i]);
            else
                foreach (var (h, note) in shown.Zip(notes))
                    if (note[i] != "") AddNote(HoursWhat(h, now) + ": " + note[i]);
        }

        void AddNote(string text)
        {
            if (text != "") LiveHoursBody.Children.Add(HoursMuted(text));
        }
    }

    /// <summary>Hinweise eines Eintrags: Wechsel, kleine Teams, Karten, Solo, Geschlossen (leer = trifft nicht zu).</summary>
    private static string[] HoursNotes(MatchHours h) => new[]
    {
        h.Views.Count > 0 ? Loc.T("mh_views", HoursJoin(h.Views.Select(v => HoursLtr(v.Queue) + " " + (Loc.I.Flow == FlowDirection.RightToLeft ? "\u200F" : "") + Loc.T("mh_min", v.Minutes)))) : "",
        h.SmallBelow > 0 ? Loc.T("mh_small", HoursLtr(h.SmallSize), h.SmallBelow) : "",
        h.Maps.Count > 0 ? Loc.T("mh_maps", HoursJoin(h.Maps.Select(HoursLtr))) : "",
        h.Queue.StartsWith("Duo", StringComparison.OrdinalIgnoreCase) || h.Queue.StartsWith("Squad", StringComparison.OrdinalIgnoreCase) ? Loc.T("mh_solo") : "",
        h.Region == "" ? Loc.T("mh_closed") : Loc.T("mh_closed_region", HoursLtr(h.Region))
    };

    /// <summary>Wochentag, Tag und Monat in der Sprache des Launchers, z. B. „Tue, 12/29“.</summary>
    private static string HoursDate(DateTimeOffset when)
    {
        var local = when.ToLocalTime();
        CultureInfo ci;
        try { ci = CultureInfo.GetCultureInfo(Loc.Lang switch { "zh" => "zh-CN", "ar" => "ar-AE", var l => l == "en" ? "en-US" : l }); } catch { ci = CultureInfo.CurrentCulture; }
        var dayMonth = Regex.Replace(ci.DateTimeFormat.ShortDatePattern, "[^Md]*y+[^Md]*", "");
        return $"{local.ToString("ddd", ci)}, {local.ToString(dayMonth, ci)}";
    }

    // Ende der laufenden Zeit: heute nur die Uhrzeit, sonst mit Tag
    private static string HoursTime(DateTimeOffset when, DateTimeOffset now) =>
        (when.ToLocalTime().Date == now.ToLocalTime().Date ? "" : HoursDate(when) + " ") + when.ToLocalTime().ToString("HH:mm");

    private TextBlock HoursMuted(string text) => new() { Text = text, FontSize = 12, Foreground = (Brush)FindResource("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
}
