using System.Text.Json;
using System.Text.RegularExpressions;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher.Roe;

/// <summary>
/// Freundesliste und Chat über den Account-Dienst des Servers (FRIENDS, FRIEND, SAY, CHAT; Barrufets LAUNCHER-API.md).
/// Alles läuft mit dem Token des gewählten Kontos über die gepinnte TLS-Verbindung; Namen und Texte gehen
/// prozentkodiert hin und kommen als JSON zurück. Der Server speichert nichts dauerhaft; der Launcher auch nicht.
/// </summary>
public static class SocialClient
{
    public sealed record Features(bool Friends, bool Chat);

    public sealed class Friend
    {
        public string Name = "", State = "offline", Room = "", MapTitle = "", ModeTitle = "";
        public bool Launcher, Custom;
        /// <summary>Online: im Spiel oder nur mit offenem Launcher.</summary>
        public bool Online => State != "offline" || Launcher;
    }

    public sealed class FriendList
    {
        public int Limit = 200;
        public List<Friend> Friends = new();
        public List<string> RequestsIn = new(), RequestsOut = new();
    }

    public sealed class ChatLine
    {
        public long Id; public long At; public string Channel = "", From = "", To = "", Text = "";
        public bool Own, Launcher;
    }

    public sealed class ChatPage
    {
        public string Name = ""; public long Cursor; public bool More, Gap;
        public List<ChatLine> Lines = new();
    }

    /// <summary>Ergebnis einer Aktion: ok, oder eine Meldung für Menschen.</summary>
    public sealed record Result(bool Ok, string Message, FriendList? List = null);

    private const int MaxReply = 512 * 1024;
    private static readonly Dictionary<string, (DateTime At, Features F)> FeatureCache = new();

    /// <summary>Kann der Server Freundesliste und Chat (VERSION: friends=1 chat=1)? Fünf Minuten zwischengespeichert.</summary>
    public static async Task<Features> FeaturesAsync(string ip, string folder)
    {
        lock (FeatureCache)
            if (FeatureCache.TryGetValue(folder, out var c) && DateTime.UtcNow - c.At < TimeSpan.FromMinutes(5)) return c.F;
        var reply = await AccountClient.InvokeAsync(ip, folder, "VERSION");
        if (reply == null || !reply.StartsWith("OK", StringComparison.Ordinal)) throw new InvalidOperationException(Problem(reply));   // nicht zwischenspeichern: nächster Takt fragt neu
        var f = new Features(Field(reply, "friends") >= 1, Field(reply, "chat") >= 1);
        lock (FeatureCache) FeatureCache[folder] = (DateTime.UtcNow, f);
        return f;
    }

    private static int Field(string? reply, string key)
    {
        if (reply == null || !reply.StartsWith("OK", StringComparison.Ordinal)) return 0;
        var m = Regex.Match(reply, $@"(?:^| ){Regex.Escape(key)}=(\d{{1,4}})(?: |$)");
        return m.Success ? int.Parse(m.Groups[1].Value) : 0;
    }

    /// <summary>Prozentkodierung für Namen und Texte (UTF-8, Leerzeichen als %20, + als %2B).</summary>
    public static string Enc(string s) => Uri.EscapeDataString(s);

    public static async Task<FriendList?> FriendsAsync(string ip, string folder, string token)
    {
        var reply = await AccountClient.InvokeAsync(ip, folder, $"FRIENDS {token}", maxBytes: MaxReply);
        if (reply == null || !reply.StartsWith("OK ", StringComparison.Ordinal)) throw new InvalidOperationException(Problem(reply));
        return ParseFriends(reply[3..]);
    }

    /// <summary>add, accept, decline oder remove.</summary>
    public static async Task<Result> FriendAsync(string ip, string folder, string token, string action, string name)
    {
        var reply = await AccountClient.InvokeAsync(ip, folder, $"FRIEND {token} {action} {Enc(name)}", maxBytes: MaxReply);
        if (reply != null && reply.StartsWith("OK ", StringComparison.Ordinal)) return new Result(true, "", ParseFriends(reply[3..]));
        return new Result(false, Problem(reply, name));
    }

    /// <summary>Welt-Zeile (to leer) oder Flüstern an einen Spieler.</summary>
    public static async Task<Result> SayAsync(string ip, string folder, string token, string to, string text)
    {
        var line = to == "" ? $"SAY {token} world {Enc(text)}" : $"SAY {token} whisper {Enc(to)} {Enc(text)}";
        var reply = await AccountClient.InvokeAsync(ip, folder, line, maxBytes: 16 * 1024);
        if (reply != null && reply.StartsWith("OK", StringComparison.Ordinal)) return new Result(true, "");
        return new Result(false, Problem(reply, to));
    }

    public static async Task<ChatPage> ChatAsync(string ip, string folder, string token, long cursor)
    {
        var reply = await AccountClient.InvokeAsync(ip, folder, cursor > 0 ? $"CHAT {token} {cursor}" : $"CHAT {token}", maxBytes: MaxReply);
        if (reply == null || !reply.StartsWith("OK ", StringComparison.Ordinal)) throw new InvalidOperationException(Problem(reply));
        using var doc = JsonDocument.Parse(reply[3..]);
        var r = doc.RootElement;
        var page = new ChatPage
        {
            Name = Str(r, "name"), Cursor = r.TryGetProperty("cursor", out var c) && c.TryGetInt64(out var cv) ? cv : cursor,
            More = Bool(r, "more"), Gap = Bool(r, "gap")
        };
        if (r.TryGetProperty("lines", out var lines) && lines.ValueKind == JsonValueKind.Array)
            foreach (var l in lines.EnumerateArray())
            {
                var ch = Str(l, "channel");
                if (ch is not ("world" or "whisper")) continue;   // unbekannte Kanäle überspringen
                page.Lines.Add(new ChatLine
                {
                    Id = l.TryGetProperty("id", out var id) && id.TryGetInt64(out var iv) ? iv : 0,
                    At = l.TryGetProperty("at", out var at) && at.TryGetInt64(out var av) ? av : 0,
                    Channel = ch, From = Clean(Str(l, "from"), 40), To = Clean(Str(l, "to"), 40), Text = Clean(Str(l, "text"), 400),
                    Own = Bool(l, "own"), Launcher = Bool(l, "launcher")
                });
            }
        return page;
    }

    private static FriendList ParseFriends(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        var list = new FriendList { Limit = r.TryGetProperty("limit", out var lim) && lim.TryGetInt32(out var lv) ? lv : 200 };
        if (r.TryGetProperty("friends", out var fr) && fr.ValueKind == JsonValueKind.Array)
            foreach (var f in fr.EnumerateArray())
            {
                var name = Clean(Str(f, "name"), 40);
                if (name == "") continue;
                var state = Str(f, "state");
                list.Friends.Add(new Friend
                {
                    Name = name, State = state is "offline" or "lobby" or "searching" or "room" or "match" ? state : "lobby",
                    Room = Clean(Str(f, "room"), 60), MapTitle = Clean(Str(f, "map_title"), 40), ModeTitle = Clean(Str(f, "mode_title"), 40),
                    Launcher = Bool(f, "launcher"), Custom = Bool(f, "custom")
                });
            }
        foreach (var (key, target) in new[] { ("requests_in", list.RequestsIn), ("requests_out", list.RequestsOut) })
            if (r.TryGetProperty(key, out var rq) && rq.ValueKind == JsonValueKind.Array)
                foreach (var q in rq.EnumerateArray()) { var n = Clean(Str(q, "name"), 40); if (n != "") target.Add(n); }
        return list;
    }

    /// <summary>Antwortcode → Meldung in der Sprache des Launchers.</summary>
    public static string Problem(string? reply, string name = "")
    {
        if (reply == null) return Loc.T("fr_err_offline_server");
        var code = reply.Split(' ', 2)[0];
        var reason = reply.Length > code.Length + 1 ? Decode(reply[(code.Length + 1)..]) : "";
        return code switch
        {
            "DENIED" => Loc.T("fr_err_denied"),
            "BANNED" => Loc.T("fr_err_banned"),
            "NONE" => Loc.T("fr_err_none"),
            "LIMIT" => Loc.T("fr_err_limit"),
            "ERROR" => Loc.T("fr_err_busy"),
            "NOTFOUND" => Loc.T("fr_err_notfound", name),
            "OFFLINE" => Loc.T("fr_err_whisper_offline", name),
            "MUTED" => long.TryParse(reason, out var until) && until > 0
                ? Loc.T("fr_err_muted_until", Dates.Stamp(DateTimeOffset.FromUnixTimeSeconds(until)))
                : Loc.T("fr_err_muted"),
            "REFUSED" => reason switch
            {
                "already friends" => Loc.T("fr_ref_already"),
                "not a friend" => Loc.T("fr_ref_notfriend"),
                "no request from that player" => Loc.T("fr_ref_norequest"),
                _ when reason.Contains("full") => Loc.T("fr_ref_full"),
                _ => Loc.T("fr_ref_other", Clean(reason, 120))
            },
            "INVALID" => reason == "that is you" ? Loc.T("fr_err_you") : Loc.T("fr_err_invalid"),
            _ => Loc.T("err_reply", Clean(reply, 80))
        };
    }

    private static string Decode(string s) { try { return Uri.UnescapeDataString(s); } catch { return s; } }

    private static string Str(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static bool Bool(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>Ohne Steuerzeichen und Richtungszeichen, gekürzt (Namen und Texte kommen von anderen Spielern).</summary>
    public static string Clean(string s, int max)
    {
        s = Regex.Replace(s, @"[\p{Cc}‎‏‪-‮⁦-⁩]", " ").Trim();
        return s.Length > max ? s[..max] + "…" : s;
    }
}
