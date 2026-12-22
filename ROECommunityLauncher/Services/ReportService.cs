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
        var c = new HttpClient(NetHandler.Create()) { Timeout = TimeSpan.FromSeconds(30) };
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

    /// <summary>Angemeldetes Spielkonto (Server, Name, Fingerabdruck wie bei Profil und Avatar) für „Meine Tickets“.</summary>
    public sealed record TicketAccount(string Server, string Name, string Owner);

    /// <summary>Ein eigenes Ticket mit Beschreibung, Stand und Antwort (Zeiten als UTC-Text vom Server).</summary>
    public sealed record TicketView(string Ticket, string Created, string Status, string Category, string Description, string Answered, string Answer);

    /// <summary>
    /// Eigene Tickets: über das angemeldete Konto (auch Tickets von anderen PCs) und über gespeicherte Nummer und Code.
    /// Gesendet werden nur Server, Name, Fingerabdruck und Nummer/Code; zurück kommen Beschreibung, Stand und Antwort.
    /// </summary>
    public static async Task<List<TicketView>> MyTicketsAsync(string supportUrl, TicketAccount? account, IEnumerable<Models.TicketRef> tickets, string? close = null)
    {
        var refs = tickets.Where(t => t.Code != "").OrderByDescending(t => t.Created).Take(10).Select(t => new { t = t.Ticket, code = t.Code }).ToList();
        var result = new List<TicketView>();
        if (refs.Count == 0 && account == null) return result;
        // Werfen statt leerer Liste: die angezeigten Tickets bleiben stehen
        if (close == null && SupportGate.Closed) throw new InvalidOperationException("support site paused");
        var url = supportUrl.TrimEnd('/') + "/api/my-tickets.php";
        ActivityLog.Net($"HTTPS {new Uri(url).Host} · my tickets ({(account != null ? "account, " : "")}{refs.Count} saved{(close != null ? ", close " + close : "")})");
        var body = new Dictionary<string, object> { ["tickets"] = refs };
        if (close != null) body["close"] = close;   // „Problem gelöst“: Ticket schließen (nur ein eigenes)
        if (account != null) { body["server"] = account.Server; body["name"] = account.Name; body["owner"] = account.Owner; }
        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var resp = await SupportGate.TrackAsync(() => Http.PostAsync(url, content));
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}");
        var text = await resp.Content.ReadAsStringAsync();
        if (text.Length > 512 * 1024) throw new InvalidOperationException("response too large");
        using var doc = JsonDocument.Parse(text);
        if (!doc.RootElement.TryGetProperty("tickets", out var arr) || arr.ValueKind != JsonValueKind.Array) return result;
        foreach (var el in arr.EnumerateArray().Take(40))
        {
            string S(string k, int max) => el.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String
                ? new string((v.GetString() ?? "").Where(c => c == '\n' || !char.IsControl(c)).Take(max).ToArray()) : "";
            var ticket = S("ticket", 16);
            if (!Regex.IsMatch(ticket, "^RoE-[A-Z0-9]{6}$")) continue;
            result.Add(new TicketView(ticket, S("created", 24), S("status", 12), S("category", 16), S("description", 4000), S("answered", 24), S("answer", 8000)));
        }
        return result;
    }

    public static string StatusUrl(string supportUrl, string ticket) =>
        supportUrl.TrimEnd('/') + "/status.php?lang=" + Uri.EscapeDataString(Loc.Lang) + "&t=" + Uri.EscapeDataString(ticket);

    public static async Task<Result> SendAsync(string supportUrl, Report r, TicketAccount? account = null)
    {
        var url = supportUrl.TrimEnd('/') + "/api/report.php";
        ActivityLog.Net($"HTTPS {new Uri(url).Host} · problem report ({r.Category}, log {(r.Log == "" ? "no" : "yes")}, diagnostics {(r.Diagnostics == "" ? "no" : "yes")})");
        var body = new
        {
            lang = Loc.Lang, category = r.Category, description = r.Description, contact = r.Contact, notify = r.Notify,
            consent = true, system = r.System, diagnostics = r.Diagnostics, log = r.Log,
            // Dem Spielkonto zuordnen, damit der Spieler das Ticket unter „Meine Tickets“ sieht (nur wenn gewünscht)
            account = account == null ? null : new { server = account.Server, name = account.Name, owner = account.Owner }
        };
        // Als fertiger Text mit Content-Length senden: Manche Webhoster (z. B. Strato) lehnen gestückelte Übertragung ab (HTTP 411).
        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var resp = await SupportGate.TrackAsync(() => Http.PostAsync(url, content));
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
        if (err is "description" or "consent") throw new InvalidOperationException(Loc.T(err == "consent" ? "rep_err_consent" : "rep_err_desc"));
        if (!resp.IsSuccessStatusCode || !Regex.IsMatch(ticket, "^RoE-[A-Z0-9]{6}$") || !Regex.IsMatch(code, "^[A-Z0-9]{8}$"))
            throw new InvalidOperationException(err is not ("" or "server") ? err : $"HTTP {(int)resp.StatusCode}");
        // Statusseite nur auf der konfigurierten Support-Adresse öffnen
        if (!status.StartsWith(supportUrl.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)) status = supportUrl.TrimEnd('/') + "/status.php";
        ActivityLog.Net($"problem report received: {ticket}");
        return new Result(ticket, code, status);
    }
}
