using System.Runtime.InteropServices;
using System.Security.Cryptography;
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
    public sealed record TicketView(string Ticket, string Created, string Status, string Category, string Description, string Answered, string Answer,
        List<TicketMessage>? Messages = null);

    /// <summary>Eine Nachricht im Verlauf. Messages == null im Ticket: die Support-Seite kennt noch keinen Verlauf.</summary>
    public sealed record TicketMessage(bool Team, string At, string Text);

    private static readonly Dictionary<string, (string Key, string Id)> Requests = new();

    /// <summary>Anfrage-Nummer gegen Doppel: bleibt je Fach gleich, solange der Inhalt gleich ist (auch nach Fehlversuch).</summary>
    internal static string RequestIdFor(string key, string slot = "report")
    {
        if (Requests.TryGetValue(slot, out var r) && r.Key == key) return r.Id;
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        Requests[slot] = (key, id);
        return id;
    }

    /// <summary>Inhalt einer Meldung für <see cref="RequestIdFor"/>: alles, was der Spieler ändern kann. Von Diagnose und
    /// Protokoll zählt nur, ob sie dabei sind (der Text ändert sich bei jedem Versuch).</summary>
    internal static string ReportKey(Report r, TicketAccount? account) => string.Join("\u001f",
        r.Category, r.Description, r.Contact, r.Notify, r.Diagnostics != "", r.Log != "", account?.Server, account?.Name, account?.Owner);

    /// <summary>Höchstens 10 Tickets mit Code abfragen: das gemeinte zuerst, dann offene vor erledigten, neueste zuerst.</summary>
    internal static List<Models.TicketRef> SelectRefs(IEnumerable<Models.TicketRef> tickets, string? first = null) =>
        tickets.Where(t => t.Code != "").OrderByDescending(t => t.Ticket == first).ThenBy(t => t.Status == "closed")
            .ThenByDescending(t => t.Created).Take(10).ToList();

    /// <summary>Nach Erfolg vergessen: derselbe Inhalt ist danach eine neue Anfrage.</summary>
    internal static void ForgetRequest(string slot = "report") => Requests.Remove(slot);

    /// <summary>Senden, bei Netzfehler oder Zeitüberschreitung (nicht bei HTTP-Antworten) einmal wiederholen.</summary>
    private static async Task<HttpResponseMessage> PostRetryAsync(string url, string json)
    {
        for (var attempt = 1; ; attempt++)
        {
            // Als fertiger Text mit Content-Length senden: Manche Webhoster (z. B. Strato) lehnen gestückelte Übertragung ab (HTTP 411).
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            try { return await SupportGate.TrackAsync(() => Http.PostAsync(url, content)); }
            catch (Exception ex) when (attempt == 1 && ex is HttpRequestException or TaskCanceledException) { await Task.Delay(TimeSpan.FromSeconds(2)); }
        }
    }

    /// <summary>
    /// Eigene Tickets: über das angemeldete Konto (auch Tickets von anderen PCs) und über gespeicherte Nummer und Code.
    /// Gesendet werden nur Server, Name, Fingerabdruck und Nummer/Code; zurück kommen Beschreibung, Stand, Antwort und Verlauf.
    /// Eine eigene Antwort (<see cref="ReplyAsync"/>) geht über dieselbe Adresse.
    /// </summary>
    public static async Task<List<TicketView>> MyTicketsAsync(string supportUrl, TicketAccount? account, IEnumerable<Models.TicketRef> tickets, string? close = null,
        string? replyTo = null, object? reply = null)
    {
        var refs = SelectRefs(tickets, replyTo ?? close).Select(t => new { t = t.Ticket, code = t.Code }).ToList();
        var result = new List<TicketView>();
        if (refs.Count == 0 && account == null) return result;
        // Werfen statt leerer Liste: die angezeigten Tickets bleiben stehen
        if (close == null && reply == null && SupportGate.Closed) throw new InvalidOperationException("support site paused");
        var url = supportUrl.TrimEnd('/') + "/api/my-tickets.php";
        if (reply != null) ActivityLog.Net($"HTTPS {new Uri(url).Host} · ticket reply ({replyTo})");
        else ActivityLog.Net($"HTTPS {new Uri(url).Host} · my tickets ({(account != null ? "account, " : "")}{refs.Count} saved{(close != null ? ", close " + close : "")})");
        var body = new Dictionary<string, object> { ["tickets"] = refs, ["thread"] = 1 };
        if (reply != null) body["reply"] = reply;
        if (close != null) body["close"] = close;   // „Problem gelöst“: Ticket schließen (nur ein eigenes)
        if (account != null) { body["server"] = account.Server; body["name"] = account.Name; body["owner"] = account.Owner; }
        var json = JsonSerializer.Serialize(body);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var resp = reply != null ? await PostRetryAsync(url, json) : await SupportGate.TrackAsync(() => Http.PostAsync(url, content));
        if (reply != null && (int)resp.StatusCode == 429) throw new InvalidOperationException("limit");
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}");
        var text = await resp.Content.ReadAsStringAsync();
        if (text.Length > 2 * 1024 * 1024) throw new InvalidOperationException("response too large");
        return ParseTickets(text);
    }

    /// <summary>Antwort auf ein eigenes Ticket; zurück kommt die neue Ticketliste. Wirft "limit" bei zu vielen Antworten.</summary>
    public static async Task<List<TicketView>> ReplyAsync(string supportUrl, TicketAccount? account, IEnumerable<Models.TicketRef> tickets, string ticket, string text)
    {
        var reply = new { t = ticket, text, request = RequestIdFor(text, ticket) };
        var list = await MyTicketsAsync(supportUrl, account, tickets, replyTo: ticket, reply: reply);
        // Ohne Verlauf in der Antwort ist nicht sicher, dass der Text angekommen ist
        if (list.FirstOrDefault(x => x.Ticket == ticket)?.Messages == null) throw new InvalidOperationException("reply not confirmed");
        ForgetRequest(ticket);
        return list;
    }

    /// <summary>Ticketliste der Support-Seite lesen: nur bekannte Felder, gekürzt und ohne Steuerzeichen.</summary>
    internal static List<TicketView> ParseTickets(string text)
    {
        var result = new List<TicketView>();
        using var doc = JsonDocument.Parse(text);
        if (!doc.RootElement.TryGetProperty("tickets", out var arr) || arr.ValueKind != JsonValueKind.Array) return result;
        foreach (var el in arr.EnumerateArray().Take(40))
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            string S(string k, int max) => Field(el, k, max);
            var ticket = S("ticket", 16);
            if (!Regex.IsMatch(ticket, "^RoE-[A-Z0-9]{6}$")) continue;
            result.Add(new TicketView(ticket, S("created", 24), S("status", 12), S("category", 16), S("description", 4000), S("answered", 24), S("answer", 8000), Messages(el)));
        }
        return result;

        static List<TicketMessage>? Messages(JsonElement el)
        {
            if (!el.TryGetProperty("messages", out var m) || m.ValueKind != JsonValueKind.Array) return null;
            var list = new List<TicketMessage>();
            foreach (var x in m.EnumerateArray())
            {
                if (x.ValueKind != JsonValueKind.Object) continue;
                var author = Field(x, "from", 8);
                var body = Field(x, "text", 8000);
                if (author is "you" or "team" && body.Trim() != "") list.Add(new TicketMessage(author == "team", Field(x, "at", 24), body));
            }
            return list.TakeLast(30).ToList();   // die neuesten 30
        }

        static string Field(JsonElement o, string k, int max) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String
            ? new string((v.GetString() ?? "").Where(c => c == '\n' || !char.IsControl(c)).Take(max).ToArray()) : "";
    }

    /// <summary>Mindestens 2 sichtbare Zeichen.</summary>
    internal static bool ReplyLongEnough(string text) =>
        new System.Globalization.StringInfo(string.Concat(text.Where(c => !char.IsControl(c) && !char.IsWhiteSpace(c)))).LengthInTextElements >= 2;

    public static string StatusUrl(string supportUrl, string ticket) =>
        supportUrl.TrimEnd('/') + "/status.php?lang=" + Uri.EscapeDataString(Loc.Lang) + "&t=" + Uri.EscapeDataString(ticket);

    public static async Task<Result> SendAsync(string supportUrl, Report r, TicketAccount? account = null)
    {
        var url = supportUrl.TrimEnd('/') + "/api/report.php";
        ActivityLog.Net($"HTTPS {new Uri(url).Host} · problem report ({r.Category}, log {(r.Log == "" ? "no" : "yes")}, diagnostics {(r.Diagnostics == "" ? "no" : "yes")})");
        var request = RequestIdFor(ReportKey(r, account));
        var body = new
        {
            request,
            lang = Loc.Lang, category = r.Category, description = r.Description, contact = r.Contact, notify = r.Notify,
            consent = true, system = r.System, diagnostics = r.Diagnostics, log = r.Log,
            // Dem Spielkonto zuordnen, damit der Spieler das Ticket unter „Meine Tickets“ sieht (nur wenn gewünscht)
            account = account == null ? null : new { server = account.Server, name = account.Name, owner = account.Owner }
        };
        using var resp = await PostRetryAsync(url, JsonSerializer.Serialize(body));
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
        ForgetRequest();
        ActivityLog.Net($"problem report received: {ticket}");
        return new Result(ticket, code, status);
    }
}
