using System.Text.Json;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Häufige Fragen von der Support-Seite (api/faq.php, öffentlich). Werden unter „Problem melden“ passend zur
/// Kategorie gezeigt, bevor jemand ein Ticket schreibt. 10 Minuten im Speicher, nichts auf der Festplatte.
/// </summary>
public static class FaqService
{
    public sealed record Item(int Id, string Category, string Question, string Answer);

    private static readonly HttpClient Http = new(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(8) };
    private static List<Item>? _cache;
    private static string _cacheLang = "";
    private static DateTime _at = DateTime.MinValue;

    static FaqService() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("ROECommunityLauncher/" + UpdateService.Current.ToString(3));

    public static async Task<List<Item>> LoadAsync(string supportUrl)
    {
        if (!ReportService.Configured(supportUrl)) return new();
        if (_cache != null && _cacheLang == Loc.Lang && DateTime.UtcNow - _at < TimeSpan.FromMinutes(10)) return _cache;
        var url = supportUrl.TrimEnd('/') + "/api/faq.php";
        ActivityLog.Net($"HTTPS {new Uri(url).Host} · FAQ");
        using var resp = await SupportGate.TrackAsync(() => Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead));
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}");
        var text = await resp.Content.ReadAsStringAsync();
        if (text.Length > 512 * 1024) throw new InvalidOperationException("response too large");
        using var doc = JsonDocument.Parse(text);
        var list = new List<Item>();
        if (doc.RootElement.TryGetProperty("items", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var el in arr.EnumerateArray())
            {
                if (!el.TryGetProperty("q", out var q) || !el.TryGetProperty("a", out var a)) continue;
                string Pick(JsonElement o)
                {
                    foreach (var l in new[] { Loc.Lang, "en", "de" })
                        if (o.ValueKind == JsonValueKind.Object && o.TryGetProperty(l, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s)
                            return s;
                    return "";
                }
                var question = Pick(q); var answer = Pick(a);
                if (question == "" || answer == "") continue;
                var cat = el.TryGetProperty("category", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() ?? "" : "";
                var id = el.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.Number && i.TryGetInt32(out var iv) ? iv : 0;
                list.Add(new Item(id, cat, question.Length > 200 ? question[..200] : question, answer.Length > 4000 ? answer[..4000] : answer));
            }
        _cache = list; _cacheLang = Loc.Lang; _at = DateTime.UtcNow;
        return list;
    }
}
