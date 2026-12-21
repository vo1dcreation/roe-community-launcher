using System.Net;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Gemeinsame Pause für die Support-Seite: Nach HTTP 5xx, 429 mit Retry-After, Zeitüberschreitung oder Netzfehler warten die
/// Hintergrundabfragen (30 s, verdoppelt bis 30 min, mindestens Retry-After). Aktionen des Spielers gehen trotzdem raus.
/// </summary>
public static class SupportGate
{
    private static readonly object Sync = new();
    private static int _failures;
    private static DateTime _until = DateTime.MinValue;
    private static DateTime _retryUntil = DateTime.MinValue;   // vom Server per Retry-After verlangt

    /// <summary>true: gerade keine Hintergrundabfragen.</summary>
    public static bool Closed { get { lock (Sync) return DateTime.UtcNow < _until || DateTime.UtcNow < _retryUntil; } }

    public static async Task<T> TrackAsync<T>(Func<Task<T>> send)
    {
        try
        {
            var result = await send();
            if (result is HttpResponseMessage r)
            {
                var limited = r.StatusCode == HttpStatusCode.TooManyRequests;
                if (limited && r.Headers.RetryAfter == null) return result;   // Limit einer einzelnen Aktion, keine Überlastung
                if (limited || Overloaded(r.StatusCode))
                {
                    Failure(r.Headers.RetryAfter?.Delta ?? r.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow);
                    return result;
                }
            }
            Success();
            return result;
        }
        // GetStringAsync/GetByteArrayAsync werfen ohne Kopfzeilen: 429 und 5xx dort als Überlastung zählen
        catch (HttpRequestException ex) when (ex.StatusCode is not { } s || s == HttpStatusCode.TooManyRequests || Overloaded(s)) { Failure(null); throw; }
        catch (OperationCanceledException) { Failure(null); throw; }
    }

    private static bool Overloaded(HttpStatusCode s) => (int)s >= 500;

    private static void Success() { lock (Sync) { _failures = 0; _until = DateTime.MinValue; } }

    private static void Failure(TimeSpan? retryAfter)
    {
        lock (Sync)
        {
            var now = DateTime.UtcNow;
            // Gleichzeitige Fehlschläge zählen nur einmal
            if (now >= _until) _until = now.AddSeconds(Math.Min(30 << Math.Min(_failures++, 6), 1800));
            if (retryAfter is { } wait && wait > _retryUntil - now) _retryUntil = now.AddSeconds(Math.Min(wait.TotalSeconds, 3600));
        }
    }
}
