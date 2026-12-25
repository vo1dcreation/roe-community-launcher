namespace ROECommunityLauncher.Services;

/// <summary>Art einer Zeile im Hinweisbereich der Spielen-Seite; die Reihenfolge hier ist die Priorität.</summary>
public enum NoticeKind { Connection, Maintenance, TourUrgent, HoursRunning, Card, Tour, HoursUpcoming, Event, News }

public static class Notices
{
    public const int MaxRows = 3;

    /// <summary>Doppelt zur Turnier- oder Zeiten-Zeile? Eine Wartungsmeldung wird nie unterdrückt.</summary>
    public static bool IsDuplicateEvent(string type, string id, DateTimeOffset? start, bool sameAsTournament, DateTimeOffset? hoursFrom) =>
        type != "maintenance" && (sameAsTournament
            || (hoursFrom is { } hf && id.StartsWith("matchmaking", StringComparison.OrdinalIgnoreCase) && start is { } s && (s - hf).Duration() < TimeSpan.FromMinutes(2)));

    /// <summary>Priorität der Event-Zeile: eine Wartung mit Beginn steht oben wie eine Wartungskarte.</summary>
    public static NoticeKind EventKind(string? type) => type == "maintenance" ? NoticeKind.Maintenance : NoticeKind.Event;

    /// <summary>
    /// Welche Zeilen erscheinen und in welcher Reihenfolge (Indizes in <paramref name="rows"/>, nach Priorität, bei
    /// gleicher Art in der Eingabereihenfolge), und wie viele sichtbare wegen der Begrenzung fehlen.
    /// </summary>
    public static (List<int> Order, int Hidden) Arrange(IReadOnlyList<(NoticeKind Kind, bool Visible)> rows, bool showAll, int max = MaxRows)
    {
        var all = Enumerable.Range(0, rows.Count).Where(i => rows[i].Visible).OrderBy(i => rows[i].Kind).ToList();
        var shown = showAll ? all : all.Take(max).ToList();
        return (shown, all.Count - shown.Count);
    }
}
