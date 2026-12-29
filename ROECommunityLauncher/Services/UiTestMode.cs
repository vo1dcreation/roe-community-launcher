using System.Text;
using System.Windows;
using ROECommunityLauncher.Models;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Offline-Testmodus für die Oberflächen-Tests (CI): <c>--ui-test &lt;sprache&gt; --ui-out &lt;ordner&gt; --ui-fixtures &lt;ordner&gt;</c>.
/// Der Launcher startet dann mit festen Beispieldaten und ohne Server, Netz oder Eingriffe ins System:
/// <list type="bullet">
/// <item>HTTP: <see cref="FixtureHttpHandler"/> antwortet aus <c>&lt;fixtures&gt;/http/…</c> (Regel dort beschrieben).</item>
/// <item>Account-Dienst (TLS, Port 8002): <see cref="AccountReply"/> liest <c>&lt;fixtures&gt;/account/&lt;BEFEHL&gt;.txt</c>; es wird nie ein Socket geöffnet.</item>
/// <item>Einstellungen, Konten und Spielordner liegen unter <c>&lt;out&gt;/appdata</c>; die echten Benutzerdaten werden nicht berührt.</item>
/// <item>Kein Einzelinstanz-Mutex, kein Ladebildschirm, keine Einrichtung, keine Update-Prüfung, kein Autostart, kein Infobereich,
/// kein Discord, kein Spielstart, kein Browser.</item>
/// </list>
/// Alles, was im Testmodus passiert (Treffer und Fehlgriffe der Fixtures, gesperrte Aktionen), steht in <c>&lt;out&gt;/ui-test.log</c>.
/// </summary>
internal static class UiTestMode
{
    public const string Arg = "--ui-test";
    public const string OutArg = "--ui-out";
    public const string FixturesArg = "--ui-fixtures";

    /// <summary>Server und Testspieler, die der Testmodus in die Einstellungen schreibt.</summary>
    public const string Server = "roe-os.de";
    public const string PlayerName = "Testpilot";
    public const string PlayerToken = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    public static bool Active { get; private set; }
    public static string Lang { get; private set; } = "en";
    public static string OutDir { get; private set; } = "";
    public static string FixtureDir { get; private set; } = "";
    /// <summary>Fehlertext, wenn <c>--ui-test</c> angegeben, aber unvollständig oder ungültig war.</summary>
    public static string Error { get; private set; } = "";

    /// <summary>Ersatz für %AppData% im Testmodus.</summary>
    public static string AppDataDir => Path.Combine(OutDir, "appdata");

    private static readonly object Gate = new();

    private static string? Value(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
    }

    /// <summary>
    /// Liest <c>--ui-test &lt;lang&gt; --ui-out &lt;dir&gt; --ui-fixtures &lt;dir&gt;</c>. true = Testmodus ist an und gültig.
    /// Fehlt <c>--ui-test</c>, bleibt alles aus (false, kein Fehlertext); ist es unvollständig, gibt es false mit <see cref="Error"/>.
    /// </summary>
    public static bool TryParse(string[] args)
    {
        Active = false; Error = "";
        if (!args.Contains(Arg)) return false;
        var lang = Value(args, Arg);
        var outDir = Value(args, OutArg);
        var fixtures = Value(args, FixturesArg);
        if (lang == null || !Loc.Languages.Any(l => l.Code == lang)) { Error = $"{Arg}: language must be one of {string.Join(", ", Loc.Languages.Select(l => l.Code))}"; return false; }
        if (outDir == null) { Error = $"{OutArg} <dir> is missing"; return false; }
        if (fixtures == null) { Error = $"{FixturesArg} <dir> is missing"; return false; }
        try
        {
            OutDir = Path.GetFullPath(outDir);
            FixtureDir = Path.GetFullPath(fixtures);
        }
        catch (Exception ex) { Error = "bad path: " + ex.Message; return false; }
        if (!Directory.Exists(FixtureDir)) { Error = $"{FixturesArg}: folder not found: {FixtureDir}"; return false; }
        Lang = lang;
        Active = true;
        try { Directory.CreateDirectory(OutDir); } catch (Exception ex) { Error = "cannot create " + OutDir + ": " + ex.Message; Active = false; return false; }
        Log($"UI test mode: lang={Lang} out={OutDir} fixtures={FixtureDir}");
        return true;
    }

    /// <summary>Zeile an <c>&lt;OutDir&gt;/ui-test.log</c> anhängen (threadsicher; nur im Testmodus).</summary>
    public static void Log(string line)
    {
        if (!Active) return;
        lock (Gate)
        {
            try { File.AppendAllText(Path.Combine(OutDir, "ui-test.log"), $"{DateTime.Now:HH:mm:ss.fff}  {line}{Environment.NewLine}", Encoding.UTF8); }
            catch { /* Logging darf nie crashen */ }
        }
    }

    /// <summary>
    /// Ersatz für jedes modale Fenster im Testmodus: blockiert nie, schreibt "DIALOG blocked …" ins Testprotokoll (der Testlauf macht daraus
    /// eine Warnung für die aktuelle Seite) und liefert das Standard- bzw. Abbruch-Ergebnis.
    /// </summary>
    public static MessageBoxResult BlockedDialog(string title, string text, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        Log($"DIALOG blocked [{title}] {text.Replace('\r', ' ').Replace('\n', ' ')}");
        if (defaultResult != MessageBoxResult.None) return defaultResult;
        return buttons switch
        {
            MessageBoxButton.OK => MessageBoxResult.OK,
            MessageBoxButton.YesNo => MessageBoxResult.No,
            _ => MessageBoxResult.Cancel
        };
    }

    /// <summary>
    /// Schreibt Einstellungen, Spielordner (leere Europa_Client.exe), Serverliste und ein Konto mit Schlüssel nach <see cref="AppDataDir"/>:
    /// Einrichtung erledigt, Sprache wie angegeben, Testspieler angemeldet, alle Hinweise, Update-Prüfung und Infobereich aus.
    /// </summary>
    public static void Prepare()
    {
        var game = Path.Combine(AppDataDir, "game");
        Directory.CreateDirectory(game);
        File.WriteAllBytes(Path.Combine(game, RoePaths.ClientExe), Array.Empty<byte>());

        SettingsService.Save(new UserSettings
        {
            SetupDone = true, Language = Lang, CheckUpdates = false, LastServer = Server,
            TrayOnClose = false, MinimizeOnPlay = false, AutostartOpen = false, DiscordStatus = false,
            PrivacyShown = true, StarHintShown = true, TrayHintShown = true,
            NotifyOnline = false, NotifyGame = false, NotifyMatch = false, NotifyRequest = false, NotifyMention = false, NotifyWhilePlaying = false,
            ChatFlash = false, ChatWorldHint = true, ChatStore = false, ShowAway = false, SolitaireStatus = false, CommunityOnline = true, AnimBackground = false,
            Tickets = { new TicketRef { Ticket = "RoE-AB12CD", Code = "K7M2QX9P", Created = DateTime.UtcNow.AddDays(-3), Status = "answered" } }
        });

        var roe = new RoeSettings { Client = game, Firewall = false, Voice = false };
        roe.AddUse(Server, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        roe.SetServerName(Server, "ROE-OS");
        roe.Save();

        AccountStore.Save(RoePaths.AccountFolder(Server),
            new List<RoeAccount> { new() { Name = PlayerName, Token = PlayerToken, LastUsed = DateTimeOffset.UtcNow.ToUnixTimeSeconds() } });
        Log($"appdata prepared: {AppDataDir} (player {PlayerName}, server {Server})");
    }

    /// <summary>
    /// Antwort des Account-Dienstes aus <c>&lt;FixtureDir&gt;/account/&lt;BEFEHL&gt;.txt</c> (BEFEHL = erstes Wort der Zeile, groß).
    /// Die erste Zeile der Datei ist die Antwort, so wie der Server sie als eine Zeile schickt (z. B. "OK players=42 …");
    /// länger als <paramref name="maxBytes"/> löst wie im echten Betrieb "reply too long" aus.
    /// Fehlt die Datei, ist das Ergebnis null, wie bei einem Server, der nicht antwortet.
    /// </summary>
    public static string? AccountReply(string line, int maxBytes)
    {
        var cmd = line.Split(' ')[0].ToUpperInvariant();
        var file = Path.Combine(FixtureDir, "account", cmd + ".txt");
        if (cmd.Length == 0 || !cmd.All(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '-') || !File.Exists(file))
        {
            Log($"ACCOUNT MISS {cmd}");
            return null;
        }
        var text = File.ReadAllText(file, Encoding.UTF8);
        var nl = text.IndexOf('\n');
        if (nl < 0 && text.Length == 0) { Log($"ACCOUNT MISS {cmd} (empty file)"); return null; }
        var reply = (nl >= 0 ? text[..nl] : text).TrimEnd('\r');
        if (Encoding.UTF8.GetByteCount(reply) >= Math.Clamp(maxBytes, 1024, 1024 * 1024)) throw new InvalidDataException("reply too long");
        Log($"ACCOUNT HIT {cmd} -> account/{cmd}.txt");
        return reply;
    }
}
