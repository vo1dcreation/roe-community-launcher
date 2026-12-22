// UiReview: schickt die Screenshots des UI-Tests (--ui-test) einzeln an Claude und schreibt einen Bericht.
// Aufruf: UiReview <resultsDir> <reportPath>
// Umgebung: ANTHROPIC_API_KEY (Pflicht), UI_REVIEW_MODEL (Standard claude-sonnet-5-5)
// Exitcodes: 0 = keine Fehler, 1 = mindestens ein Fehler (von Claude oder aus den automatischen Prüfungen), 2 = Aufruf/Schlüssel fehlt
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Anthropic;
using Anthropic.Helpers;
using Anthropic.Models.Messages;
using Anthropic.Services;

if (args.Length < 2)
{
    Console.Error.WriteLine("Aufruf: UiReview <resultsDir> <reportPath>");
    return 2;
}

if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")))
{
    Console.Error.WriteLine("ANTHROPIC_API_KEY fehlt. Die Claude-Prüfung wird nicht gestartet.");
    return 2;
}

var resultsDir = Path.GetFullPath(args[0]);
var reportPath = Path.GetFullPath(args[1]);
var model = Environment.GetEnvironmentVariable("UI_REVIEW_MODEL");
if (string.IsNullOrWhiteSpace(model)) model = "claude-sonnet-5-5";

if (!Directory.Exists(resultsDir))
{
    Console.Error.WriteLine($"Ergebnisordner nicht gefunden: {resultsDir}");
    return 2;
}

var jsonRead = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

// Alle manifest.json einsammeln (pro Sprachlauf eine)
var manifests = new List<(string Dir, Manifest Data)>();
foreach (var path in Directory.EnumerateFiles(resultsDir, "manifest.json", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
{
    try
    {
        var m = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path), jsonRead);
        if (m != null) manifests.Add((Path.GetDirectoryName(path)!, m));
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"manifest.json nicht lesbar ({path}): {ex.Message}");
    }
}

if (manifests.Count == 0)
{
    Console.Error.WriteLine($"Keine manifest.json unter {resultsDir} gefunden.");
    return 2;
}

// Das SDK wiederholt bei 408/409/429/5xx und Verbindungsfehlern selbst (Standard 2, hier 5, mit Backoff und retry-after).
// Deshalb gibt es hier keine eigene Wiederholung.
var client = new AnthropicClient { MaxRetries = 5 };

var jobs = new List<ScreenResult>();
var checks = new List<CheckResult>();
foreach (var (dir, m) in manifests)
{
    foreach (var c in m.Checks ?? [])
        checks.Add(new CheckResult(m.Lang ?? "?", c.Page ?? "", c.Size ?? "", NormalizeSeverity(c.Severity), c.Message ?? ""));

    foreach (var s in m.Screens ?? [])
    {
        var file = ResolveFile(dir, resultsDir, s.File);
        jobs.Add(new ScreenResult { Lang = m.Lang ?? "?", Page = s.Page ?? "", Size = s.Size ?? "", Description = s.Description ?? "", FilePath = file, File = s.File ?? "" });
    }
}

Console.WriteLine($"{jobs.Count} Screenshots, Modell {model}, 4 parallel.");

long inputTokens = 0, outputTokens = 0;
using var gate = new SemaphoreSlim(4);
await Task.WhenAll(jobs.Select(async job =>
{
    await gate.WaitAsync();
    try
    {
        await ReviewAsync(job);
    }
    finally
    {
        gate.Release();
    }
}));

async Task ReviewAsync(ScreenResult job)
{
    if (job.FilePath == null || !System.IO.File.Exists(job.FilePath))
    {
        job.Error = $"Screenshot-Datei fehlt: {job.File}";
        return;
    }
    try
    {
        var bytes = await System.IO.File.ReadAllBytesAsync(job.FilePath);
        var content = new List<ContentBlockParam>
        {
            new ImageBlockParam
            {
                Source = new Base64ImageSource { Data = Convert.ToBase64String(bytes), MediaType = MediaType.ImagePng },
            },
            new TextBlockParam { Text = BuildPrompt(job) },
        };
        var response = await client.Messages.Create<ReviewAnswer>(new MessageCreateParams
        {
            Model = model!,
            MaxTokens = 1500,
            Messages = [new UserMessageParam { Content = content }],
        });
        Interlocked.Add(ref inputTokens, response.Usage.InputTokens);
        Interlocked.Add(ref outputTokens, response.Usage.OutputTokens);

        var answer = response.Content.Select(b => b.Parsed()).FirstOrDefault(a => a != null);
        if (answer == null)
        {
            job.Error = "Claude hat keine auswertbare Antwort geliefert (Stop-Grund: " + response.StopReason + ").";
            return;
        }
        job.Ok = answer.Ok;
        foreach (var f in answer.Findings ?? [])
            job.Findings.Add(new Finding { Severity = NormalizeSeverity(f.Severity), Element = f.Element ?? "", Problem = f.Problem ?? "" });
    }
    catch (Exception ex)
    {
        job.Error = $"{ex.GetType().Name}: {ex.Message}";
    }
}

// Fehler bei der Anfrage selbst zählen als Fehler, damit nichts unbemerkt ungeprüft bleibt.
int ErrorCount(IEnumerable<ScreenResult> r) => r.Sum(x => x.Findings.Count(f => f.Severity == "error") + (x.Error != null ? 1 : 0));
int WarnCount(IEnumerable<ScreenResult> r) => r.Sum(x => x.Findings.Count(f => f.Severity == "warning"));
int HintCount(IEnumerable<ScreenResult> r) => r.Sum(x => x.Findings.Count(f => f.Severity == "hint"));

var totalErrors = ErrorCount(jobs) + checks.Count(c => c.Severity == "error");
var totalWarnings = WarnCount(jobs) + checks.Count(c => c.Severity == "warning");

// Markdown-Bericht
var sb = new StringBuilder();
sb.AppendLine("# Oberflächen-Check: Bericht");
sb.AppendLine();
sb.AppendLine($"Modell: `{model}` · Screenshots: {jobs.Count} · **Fehler: {totalErrors}** · Warnungen: {totalWarnings}");
sb.AppendLine();

if (checks.Count > 0)
{
    sb.AppendLine("## Automatische Prüfungen");
    sb.AppendLine();
    sb.AppendLine("| Sprache | Seite | Größe | Stufe | Meldung |");
    sb.AppendLine("|---|---|---|---|---|");
    foreach (var c in checks.OrderBy(c => c.Severity == "error" ? 0 : 1).ThenBy(c => c.Lang, StringComparer.Ordinal))
        sb.AppendLine($"| {c.Lang} | {Cell(c.Page)} | {c.Size} | {c.Severity} | {Cell(c.Message)} |");
    sb.AppendLine();
}

sb.AppendLine("## Übersicht");
sb.AppendLine();
sb.AppendLine("| Sprache | Größe | Screenshots | Fehler | Warnungen | Hinweise |");
sb.AppendLine("|---|---|---|---|---|---|");
foreach (var g in jobs.GroupBy(j => (j.Lang, j.Size)).OrderBy(g => g.Key.Lang, StringComparer.Ordinal).ThenBy(g => g.Key.Size, StringComparer.Ordinal))
{
    var ce = checks.Count(c => c.Lang == g.Key.Lang && c.Size == g.Key.Size && c.Severity == "error");
    var cw = checks.Count(c => c.Lang == g.Key.Lang && c.Size == g.Key.Size && c.Severity == "warning");
    sb.AppendLine($"| {g.Key.Lang} | {g.Key.Size} | {g.Count()} | {ErrorCount(g) + ce} | {WarnCount(g) + cw} | {HintCount(g)} |");
}
sb.AppendLine();

sb.AppendLine("## Einzelne Screenshots");
sb.AppendLine();
foreach (var j in jobs.OrderBy(j => j.Lang, StringComparer.Ordinal).ThenBy(j => j.Size, StringComparer.Ordinal).ThenBy(j => j.Page, StringComparer.Ordinal))
{
    var mark = j.Error != null || j.Findings.Any(f => f.Severity == "error") ? "FEHLER" : j.Findings.Any(f => f.Severity == "warning") ? "Warnung" : "ok";
    sb.AppendLine($"### {j.Lang} · {j.Size} · {j.Page} ({mark})");
    sb.AppendLine();
    if (!string.IsNullOrEmpty(j.Description)) sb.AppendLine($"Seite: {j.Description} · Datei: `{j.File}`");
    sb.AppendLine();
    if (j.Error != null) sb.AppendLine($"- **Prüfung fehlgeschlagen:** {j.Error}");
    foreach (var f in j.Findings)
        sb.AppendLine($"- **{f.Severity}** · {f.Element}: {f.Problem}");
    if (j.Error == null && j.Findings.Count == 0) sb.AppendLine("Keine Auffälligkeiten.");
    sb.AppendLine();
}

sb.AppendLine("## Verbrauch");
sb.AppendLine();
sb.AppendLine($"Eingabe-Token: {inputTokens:N0} · Ausgabe-Token: {outputTokens:N0}");

Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(false));

var jsonPath = Path.Combine(Path.GetDirectoryName(reportPath)!, "report.json");
File.WriteAllText(jsonPath, JsonSerializer.Serialize(new
{
    model,
    errors = totalErrors,
    warnings = totalWarnings,
    inputTokens,
    outputTokens,
    checks,
    screens = jobs,
}, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), new UTF8Encoding(false));

Console.WriteLine($"Bericht: {reportPath} · Fehler {totalErrors}, Warnungen {totalWarnings}");
return totalErrors > 0 ? 1 : 0;

static string NormalizeSeverity(string? s) => (s ?? "").Trim().ToLowerInvariant() switch
{
    "error" => "error",
    "warning" => "warning",
    _ => "hint",
};

static string Cell(string s) => s.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");

// Die Datei steht im Manifest relativ zum Ausgabeordner; je nach Aufruf ist das der Ordner der manifest.json oder dessen Elternordner oder der Ergebnisordner.
static string? ResolveFile(string manifestDir, string resultsDir, string? file)
{
    if (string.IsNullOrWhiteSpace(file)) return null;
    var rel = file.Replace('/', Path.DirectorySeparatorChar);
    var parent = Path.GetDirectoryName(manifestDir);
    foreach (var baseDir in new[] { manifestDir, parent, resultsDir })
    {
        if (baseDir == null) continue;
        var p = Path.Combine(baseDir, rel);
        if (System.IO.File.Exists(p)) return p;
    }
    return Path.Combine(manifestDir, rel);
}

static string BuildPrompt(ScreenResult j)
{
    var rtl = j.Lang == "ar" ? " Arabic must be laid out right-to-left (mirrored layout, text aligned right)." : "";
    return $"""
        This is a screenshot of the RoE Community Launcher, a WPF game launcher for Windows with a dark theme.
        Page: "{j.Page}" ({j.Description}). UI language: "{j.Lang}". Window size: {j.Size} pixels.{rtl}

        Review the UI for visual and language defects:
        - clipped or truncated text, text running outside its container or the window
        - overlapping elements
        - untranslated text, text in the wrong language, or raw text keys such as "prf_title"
        - broken right-to-left layout (Arabic only)
        - empty areas that look like missing data or a failed load
        - broken or missing icons or images
        - unreadable contrast
        Ignore the content of the sample data (player names, numbers, messages are invented). Do not comment on design taste.
        Only report real defects you can see. If the screen looks fine, return ok=true and an empty findings list.
        Write each finding in German: severity "error" (clearly broken), "warning" (probably a problem) or "hint" (minor);
        element = the affected UI element; problem = what is wrong, short.
        """;
}

// ---- Datenmodelle ----

public class ReviewAnswer
{
    [SchemaProperty("True if the screen has no defects")]
    public bool Ok { get; set; }

    [SchemaProperty("List of defects found; empty if ok")]
    public List<ReviewFinding> Findings { get; set; } = [];
}

public class ReviewFinding
{
    [SchemaProperty("Severity of the defect", Enum = new object[] { "error", "warning", "hint" })]
    public string Severity { get; set; } = "";

    [SchemaProperty("The affected UI element")]
    public string Element { get; set; } = "";

    [SchemaProperty("What is wrong, short, in German")]
    public string Problem { get; set; } = "";
}

public class Manifest
{
    public string? Lang { get; set; }
    public List<ManifestScreen>? Screens { get; set; }
    public List<ManifestCheck>? Checks { get; set; }
}

public class ManifestScreen
{
    public string? Page { get; set; }
    public string? Size { get; set; }
    public string? File { get; set; }
    public string? Description { get; set; }
}

public class ManifestCheck
{
    public string? Page { get; set; }
    public string? Size { get; set; }
    public string? Severity { get; set; }
    public string? Message { get; set; }
}

public record CheckResult(string Lang, string Page, string Size, string Severity, string Message);

public class Finding
{
    public string Severity { get; set; } = "";
    public string Element { get; set; } = "";
    public string Problem { get; set; } = "";
}

public class ScreenResult
{
    public string Lang { get; set; } = "";
    public string Page { get; set; } = "";
    public string Size { get; set; } = "";
    public string Description { get; set; } = "";
    public string File { get; set; } = "";
    [JsonIgnore] public string? FilePath { get; set; }
    public bool? Ok { get; set; }
    public string? Error { get; set; }
    public List<Finding> Findings { get; } = [];
}
