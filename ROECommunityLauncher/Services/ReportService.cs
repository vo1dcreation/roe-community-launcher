using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>„Problem melden“: Bericht zusammenstellen (vollständig in der Vorschau sichtbar) und an die Support-Seite senden.</summary>
public static class ReportService
{
    public static readonly string[] Categories = { "start", "connection", "voice", "launcher", "account", "feedback", "other" };
    private const int LogLines = 300;

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"ROECommunityLauncher/{UpdateService.Current.ToString(3)}");
        c.DefaultRequestHeaders.Add("X-RoE-Launcher", UpdateService.Current.ToString(3));
        return c;
    }

    public static bool Configured(string? supportUrl) =>
        Uri.TryCreate(supportUrl, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps;

    /// <summary>Einstellung „Community-Funktionen der Support-Seite“ aus: keine Avatare, Roadmap, Solitär online,
    /// Profile, Postfach, Streams. „Problem melden“ bleibt (sendet nur auf Klick des Spielers).</summary>
    public static bool CommunityOff { get; set; }

    public static bool Community(string? supportUrl) => !CommunityOff && Configured(supportUrl);

    public sealed record Report(string Category, string Description, string Contact, bool Notify, string System, string Diagnostics, string Log);

    /// <summary>Persönliche Pfade und Schlüssel unkenntlich machen (Benutzerordner, 64-stellige Schlüssel).</summary>
    public static string Anonymize(string text)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 3) text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        var user = Environment.UserName;
        if (user.Length > 2) text = Regex.Replace(text, $@"(?<=\\){Regex.Escape(user)}(?=\\)", "%USERNAME%", RegexOptions.IgnoreCase);
        return Regex.Replace(text, @"\b[0-9a-fA-F]{64}\b", "[removed]");
    }

    /// <summary>Letzte Zeilen von launcher.log (ohne die Datei zu sperren).</summary>
    public static string ReadLog()
    {
        try
        {
            if (!File.Exists(AppPaths.LogFile)) return "";
            using var fs = new FileStream(AppPaths.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            var lines = sr.ReadToEnd().Split('\n');
            return Anonymize(string.Join("\n", lines.TakeLast(LogLines)).Trim());
        }
        catch (Exception ex) { return "(log not readable: " + ex.Message + ")"; }
    }

    public static string SystemInfo(string server, bool dx12, bool voice, bool? firewall) => Anonymize(string.Join("\n", new[]
    {
        $"Launcher: {UpdateService.Current.ToString(3)} ({RuntimeInformation.ProcessArchitecture})",
        $"Windows: {RuntimeInformation.OSDescription}",
        $".NET: {RuntimeInformation.FrameworkDescription}",
        $"Language: {Loc.Lang}",
        $"Server: {server}",
        $"DirectX 12: {(dx12 ? "on" : "off")} · Voice chat: {(voice ? "on" : "off")} · Firewall rules: {(firewall == null ? "not asked" : firewall == true ? "on" : "off")}"
    }));

    public static string Preview(Report r) => string.Join("\n\n", new[]
    {
        $"Category: {r.Category}",
        $"Description:\n{r.Description}",
        $"Contact: {(r.Contact == "" ? "–" : r.Contact)}{(r.Notify ? " (notify)" : "")}",
        $"System:\n{r.System}",
        r.Diagnostics == "" ? "" : $"Diagnostics:\n{r.Diagnostics}",
        r.Log == "" ? "" : $"Log (last {LogLines} lines):\n{r.Log}"
    }.Where(s => s != ""));

    public sealed record Result(string Ticket, string Code, string StatusUrl);

    public sealed record TicketState(string Ticket, string Status, string Answered, string Answer);

    /// <summary>Stand eigener Tickets abfragen (nur Nummer und Code werden gesendet; Antwort: Status und Antworttext).</summary>
    public static async Task<List<TicketState>> TicketStatesAsync(string supportUrl, IEnumerable<Models.TicketRef> tickets)
    {
        var list = tickets.Take(10).Select(t => new { t = t.Ticket, code = t.Code }).ToList();
        var result = new List<TicketState>();
        if (list.Count == 0) return result;
        var url = supportUrl.TrimEnd('/') + "/api/ticket-status.php";
        ActivityLog.Net($"HTTPS {new Uri(url).Host} · ticket status ({list.Count})");
        using var content = new StringContent(JsonSerializer.Serialize(new { tickets = list }), Encoding.UTF8, "application/json");
        using var resp = await Http.PostAsync(url, content);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}");
        var text = await resp.Content.ReadAsStringAsync();
        if (text.Length > 256 * 1024) throw new InvalidOperationException("response too large");
        using var doc = JsonDocument.Parse(text);
        if (!doc.RootElement.TryGetProperty("tickets", out var arr) || arr.ValueKind != JsonValueKind.Array) return result;
        foreach (var el in arr.EnumerateArray())
        {
            string S(string k) => el.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            var ticket = S("ticket");
            if (!Regex.IsMatch(ticket, "^RoE-[A-Z0-9]{6}$")) continue;
            result.Add(new TicketState(ticket, S("status"), S("answered"), S("answer")));
        }
        return result;
    }

    public static string StatusUrl(string supportUrl, string ticket) =>
        supportUrl.TrimEnd('/') + "/status.php?lang=" + Uri.EscapeDataString(Loc.Lang) + "&t=" + Uri.EscapeDataString(ticket);

    public static async Task<Result> SendAsync(string supportUrl, Report r)
    {
        var url = supportUrl.TrimEnd('/') + "/api/report.php";
        ActivityLog.Net($"HTTPS {new Uri(url).Host} · problem report ({r.Category}, log {(r.Log == "" ? "no" : "yes")}, diagnostics {(r.Diagnostics == "" ? "no" : "yes")})");
        var body = new
        {
            lang = Loc.Lang, category = r.Category, description = r.Description, contact = r.Contact, notify = r.Notify,
            consent = true, system = r.System, diagnostics = r.Diagnostics, log = r.Log
        };
        // Als fertiger Text mit Content-Length senden: Manche Webhoster (z. B. Strato) lehnen gestückelte Übertragung ab (HTTP 411).
        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var resp = await Http.PostAsync(url, content);
        var text = await resp.Content.ReadAsStringAsync();
        if (text.Length > 8192) text = text[..8192];
        string err = "", ticket = "", code = "", status = "";
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var e)) err = e.GetString() ?? "";
            if (root.TryGetProperty("ticket", out var t)) ticket = t.GetString() ?? "";
            if (root.TryGetProperty("code", out var c)) code = c.GetString() ?? "";
            if (root.TryGetProperty("status_url", out var s)) status = s.GetString() ?? "";
        }
        catch (JsonException) { }
        if ((int)resp.StatusCode == 429 || err == "limit") throw new InvalidOperationException(Loc.T("rep_err_limit"));
        if (!resp.IsSuccessStatusCode || !Regex.IsMatch(ticket, "^RoE-[A-Z0-9]{6}$") || !Regex.IsMatch(code, "^[A-Z0-9]{8}$"))
            throw new InvalidOperationException(err != "" ? err : $"HTTP {(int)resp.StatusCode}");
        // Statusseite nur auf der konfigurierten Support-Adresse öffnen
        if (!status.StartsWith(supportUrl.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)) status = supportUrl.TrimEnd('/') + "/status.php";
        ActivityLog.Net($"problem report received: {ticket}");
        return new Result(ticket, code, status);
    }
}
