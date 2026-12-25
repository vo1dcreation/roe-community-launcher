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
        var hours = _liveState?.Hours.Where(h => h.Current(now) != null || h.Next(now) != null).ToList() ?? new();
        RenderHoursBanner(hours, now);
        RenderHoursCard(hours, now);
    }

    // Arabisch: lateinische Namen mit LRM einrahmen, damit Klammern und Wortfolge nicht umsortiert werden
    private static string HoursLtr(string s) => Loc.I.Flow == FlowDirection.RightToLeft ? "\u200E" + s + "\u200E" : s;
    private static string HoursJoin(IEnumerable<string> parts) =>
        string.Join(Loc.I.Flow == FlowDirection.RightToLeft ? "\u200F · " : " · ", parts.Where(p => p != ""));

    /// <summary>Was alle spielen, z. B. „Squad FPP (EU)“.</summary>
    private static string HoursWhat(MatchHours h, DateTimeOffset now)
    {
        var region = h.Region != "" ? $"({h.Region})" : "";
        var queue = h.Current(now) != null ? h.QueueAt(now) : h.ComingQueue();
        if (queue != "") return HoursLtr(region != "" ? queue + " " + region : queue);
        return region != "" ? Loc.T("mh_one") + " " + HoursLtr(region) : Loc.T("mh_one");
    }

    /// <summary>Der nächste Wechsel in der laufenden Zeit, z. B. „ab 21:30 Squad TPP“.</summary>
    private static string HoursSwitch(MatchHours h, DateTimeOffset now) =>
        h.NextSwitch(now) is { } v ? Loc.T("mh_switch", HoursLtr(v.Queue), v.At.ToLocalTime().ToString("t")) : "";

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

        var dock = new DockPanel();
        var details = new Button { Content = Loc.T("mh_details"), Padding = new Thickness(14, 6, 14, 6), FontSize = 11, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        details.Click += async (_, _) => { ShowPage("live"); await RefreshLiveAsync(true); };
        DockPanel.SetDock(details, Dock.Right);
        dock.Children.Add(details);

        if (current == null && h.Next(now) is { } next)
        {
            var cd = new TextBlock { Text = Countdown(next.From - now), FontSize = 20, FontWeight = FontWeights.Black, Foreground = (Brush)FindResource("OrangeBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(cd, Dock.Right);
            dock.Children.Add(cd);
        }

        var chipEl = new Border { Style = (Style)FindResource("Chip"), Background = current != null ? OkBrush : (Brush)FindResource("OrangeBrush"), VerticalAlignment = VerticalAlignment.Center,
                                  Child = new TextBlock { Text = Loc.T("mh_chip"), FontSize = 10, FontWeight = FontWeights.Black, Foreground = (Brush)FindResource("InkBrush") } };
        DockPanel.SetDock(chipEl, Dock.Left);
        dock.Children.Add(chipEl);

        var title = Loc.T(current != null ? "mh_now" : "mh_next", HoursWhat(h, now));
        var line = current is { } c ? HoursJoin(new[] { Loc.T("ev_until", EventTime(c.Until)), HoursSwitch(h, now), HoursFill(h) }) : EventTime(h.Next(now)!.Value.From);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        texts.Children.Add(new TextBlock { Text = line, FontSize = 11, Foreground = (Brush)FindResource("MutedBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
        dock.Children.Add(texts);
        HoursBanner.Child = dock;
    }

    private void RenderHoursCard(List<MatchHours> hours, DateTimeOffset now)
    {
        LiveHours.Visibility = hours.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (hours.Count == 0) { LiveHours.Child = null; return; }
        var card = new StackPanel();
        var sorted = HoursSorted(hours, now);
        // Kleine Teams, Karten, Solo-Hinweis, Geschlossen: bei allen gleich nur einmal am Ende
        var notes = sorted.Select(h => new[]
        {
            h.SmallBelow > 0 ? Loc.T("mh_small", HoursLtr(h.SmallSize), h.SmallBelow) : "",
            h.Maps.Count > 0 ? Loc.T("mh_maps", HoursJoin(h.Maps.Select(HoursLtr))) : "",
            h.Queue.StartsWith("Duo", StringComparison.OrdinalIgnoreCase) || h.Queue.StartsWith("Squad", StringComparison.OrdinalIgnoreCase) ? Loc.T("mh_solo") : "",
            h.Region == "" ? Loc.T("mh_closed") : Loc.T("mh_closed_region", HoursLtr(h.Region))
        }).ToList();
        var shared = Enumerable.Range(0, 4).Select(i => notes.Count > 1 && notes.All(n => n[i] == notes[0][i])).ToArray();
        foreach (var (h, note) in sorted.Zip(notes))
        {
            var current = h.Current(now);
            var next = h.Next(now);
            var first = current ?? next!.Value;   // die Liste enthält nur Einträge mit laufender oder kommender Zeit
            var what = HoursWhat(h, now);

            var head = TrSection(Loc.T("mh_title") + " · " + what);
            head.TextWrapping = TextWrapping.Wrap;
            head.Margin = new Thickness(0, card.Children.Count > 0 ? 18 : 0, 0, 8);
            card.Children.Add(head);

            var state = current is { } c
                ? HoursJoin(new[] { Loc.T("mh_now", what), Loc.T("ev_until", EventTime(c.Until)), HoursSwitch(h, now), HoursFill(h) })
                : HoursJoin(new[] { Loc.T("mh_next", what), EventTime(first.From), Countdown(first.From - now) });
            card.Children.Add(new TextBlock { Text = state, FontWeight = FontWeights.Bold, FontSize = 13, TextWrapping = TextWrapping.Wrap });

            if (h.Views.Count > 0) card.Children.Add(HoursMuted(Loc.T("mh_views", HoursJoin(h.Views.Select(v => HoursLtr(v.Queue) + " " + (Loc.I.Flow == FlowDirection.RightToLeft ? "\u200F" : "") + Loc.T("mh_min", v.Minutes))))));
            for (var i = 0; i < note.Length; i++)
                if (!shared[i] && note[i] != "") card.Children.Add(HoursMuted(note[i]));
            var more = h.Times.Where(t => t.From > first.From).Take(3).Select(t => EventTime(t.From)).ToList();
            if (more.Count > 0) card.Children.Add(HoursMuted(Loc.T("mh_times", HoursJoin(more))));
        }
        var end = Enumerable.Range(0, 4).Where(i => shared[i] && notes[0][i] != "").Select(i => HoursMuted(notes[0][i])).ToList();
        if (end.Count > 0) end[0].Margin = new Thickness(0, 18, 0, 0);
        foreach (var line in end) card.Children.Add(line);
        LiveHours.Child = card;
    }

    private TextBlock HoursMuted(string text) => new() { Text = text, FontSize = 12, Foreground = (Brush)FindResource("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
}
