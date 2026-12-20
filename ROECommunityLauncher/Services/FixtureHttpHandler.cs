using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ROECommunityLauncher.Services;

/// <summary>
/// HTTP-Ersatz für den Testmodus (siehe <see cref="UiTestMode"/>): Es geht nichts ins Netz, jede Anfrage wird aus Dateien beantwortet.
/// <para>
/// <b>Zuordnung Adresse → Datei</b> (unter <c>&lt;FixtureDir&gt;/http/</c>):
/// <c>https://host/a/b/c?x=1&amp;y=2</c> → <c>host/a/b/c</c>, ohne Port, Schema und Fragment; ohne Pfad heißt die Datei <c>index</c>.
/// </para>
/// <para>
/// <b>Abfrage (Query):</b> Schlüssel und Werte werden entschlüsselt, jedes Zeichen außer Buchstaben, Ziffern, <c>. _ -</c> wird zu <c>_</c>;
/// die Paare heißen <c>schluessel=wert</c> und sind mit <c>&amp;</c> verbunden. Die Query-Variante wird mit <c>__</c> an den Dateinamen gehängt,
/// vor der Endung, wenn der Name eine bekannte hat (<c>.json .png .jpg .jpeg .txt</c>), sonst vor der Suffix-Suche unten.
/// Beispiel: <c>/api/public/v1/leaderboard?sort=rating</c> → <c>…/leaderboard__sort=rating.json</c>.
/// </para>
/// <para>
/// <b>Reihenfolge der Suche</b> (der erste Treffer gewinnt, sonst 404):
/// 1. mit Query: die ganze Query, dann die Query ohne das jeweils letzte Paar (kürzere Anfänge), dann jedes einzelne Paar;
/// 2. ohne Query. Je Variante wird erst der Name selbst, dann <c>Name.json</c>, dann <c>Name.txt</c> versucht
/// (so passt <c>api/streams.php</c> zu <c>api/streams.php.json</c>, und <c>api/public/v1</c> zu <c>v1.json</c> neben dem Ordner <c>v1/</c>).
/// </para>
/// <para>
/// <b>POST mit JSON-Körper</b> (Support-Seite: <c>api/roadmap.php</c>, <c>profile.php</c> …): Als Query gelten <c>action</c> und, falls vorhanden,
/// <c>player</c>, <c>id</c>, <c>view</c> aus dem Körper (in dieser Reihenfolge), z. B. <c>profile.php__action=get&amp;player=Rival_Fox.json</c>.
/// Konto-Angaben (server, name, owner) bleiben außen vor.
/// </para>
/// Content-Type nach Endung der gefundenen Datei: json, png, jpg/jpeg, txt. Jede Anfrage steht als "HTTP HIT url -> datei"
/// bzw. "HTTP MISS url" in ui-test.log.
/// </summary>
internal sealed class FixtureHttpHandler : HttpMessageHandler
{
    private static readonly string[] KnownExt = { ".json", ".png", ".jpg", ".jpeg", ".txt" };
    private static readonly string[] Suffixes = { "", ".json", ".txt" };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri ?? throw new InvalidOperationException("request without address");
        List<(string Key, string Value)> pairs;
        string note = "";
        if (request.Content != null && request.Method != HttpMethod.Get)
        {
            pairs = BodyPairs(await request.Content.ReadAsStringAsync(cancellationToken));
            note = $" [{request.Method} {string.Join("&", pairs.Select(p => p.Key + "=" + p.Value))}]";
        }
        else pairs = QueryPairs(uri.Query);

        var file = Find(uri, pairs);
        if (file == null)
        {
            UiTestMode.Log($"HTTP MISS {uri}{note}");
            return new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request, Content = new ByteArrayContent([]) };
        }
        try
        {
            var bytes = await File.ReadAllBytesAsync(file, cancellationToken);
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue(MediaType(file)) { CharSet = MediaType(file) is "application/json" or "text/plain" ? "utf-8" : null };
            UiTestMode.Log($"HTTP HIT {uri}{note} -> {Path.GetRelativePath(UiTestMode.FixtureDir, file).Replace('\\', '/')}");
            return new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = content };
        }
        catch (IOException ex)
        {
            UiTestMode.Log($"HTTP MISS {uri}{note} (cannot read {file}: {ex.Message})");
            return new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request, Content = new ByteArrayContent([]) };
        }
    }

    private static string MediaType(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".json" => "application/json",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".txt" => "text/plain",
        _ => "application/octet-stream"
    };

    /// <summary>Jedes Zeichen außer Buchstaben, Ziffern, Punkt, Unterstrich und Minus wird zu "_".</summary>
    private static string Clean(string s) => new(s.Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_').ToArray());

    private static string Unescape(string s)
    {
        try { return Uri.UnescapeDataString(s.Replace('+', ' ')); } catch (UriFormatException) { return s; }
    }

    private static List<(string, string)> QueryPairs(string query)
    {
        var list = new List<(string, string)>();
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            list.Add(eq < 0 ? (Clean(Unescape(part)), "") : (Clean(Unescape(part[..eq])), Clean(Unescape(part[(eq + 1)..]))));
        }
        return list;
    }

    private static List<(string Key, string Value)> BodyPairs(string body)
    {
        var list = new List<(string Key, string Value)>();
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return list;
            foreach (var key in new[] { "action", "player", "id", "view" })
                if (doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                    list.Add((key, Clean(v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.GetRawText())));
        }
        catch (JsonException) { }
        return list;
    }

    private static string? Find(Uri uri, List<(string Key, string Value)> pairs)
    {
        var segments = Uri.UnescapeDataString(uri.AbsolutePath).Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (segments.Count == 0) segments.Add("index");
        if (segments.Any(s => s is "." or "..")) return null;
        var dir = Path.Combine(new[] { UiTestMode.FixtureDir, "http", Clean(uri.Host.ToLowerInvariant()) }
            .Concat(segments.Take(segments.Count - 1).Select(s => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)))).ToArray());
        var name = string.Concat(segments[^1].Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

        // Query-Varianten: ganz, kürzere Anfänge, einzelne Paare, zuletzt ohne
        var variants = new List<string>();
        string Join(IEnumerable<(string Key, string Value)> ps) => string.Join("&", ps.Select(x => x.Value == "" ? x.Key : $"{x.Key}={x.Value}"));
        for (var n = pairs.Count; n >= 1; n--) variants.Add(Join(pairs.Take(n)));
        foreach (var p in pairs) variants.Add(Join(new[] { p }));
        variants.Add("");

        var ext = Path.GetExtension(name);
        var known = KnownExt.Contains(ext.ToLowerInvariant());
        foreach (var q in variants.Distinct())
        {
            var stem = q == "" ? name : known ? Path.GetFileNameWithoutExtension(name) + "__" + q + ext : name + "__" + q;
            foreach (var suffix in Suffixes)
            {
                var candidate = Path.Combine(dir, stem + suffix);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }
}
