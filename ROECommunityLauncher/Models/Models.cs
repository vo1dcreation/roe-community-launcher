using System.Text.Json;

namespace ROECommunityLauncher.Models;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
}

public sealed class UserSettings
{
    /// <summary>Nur zur Übernahme aus v0.2/v0.3; der Spielordner steht jetzt in roe-join.json.</summary>
    public string GameFolder { get; set; } = "";
    public bool SetupDone { get; set; }
    public bool SkipFileCheck { get; set; }
    /// <summary>Spieler hat bestätigt, dass die Steam-Startoption eingetragen ist (Steam speichert sie teils erst beim Beenden).</summary>
    public bool SteamLaunchConfirmed { get; set; }
    /// <summary>de, en, zh, ru, ar; leer = Englisch.</summary>
    public string Language { get; set; } = "";
    public bool CheckUpdates { get; set; } = true;
    /// <summary>IDs bereits gelesener Neuigkeiten (für den Hinweis „neu“).</summary>
    public List<string> SeenNews { get; set; } = new();
    /// <summary>Version, zu der beim Start bereits nachgefragt wurde (keine wiederholte Rückfrage).</summary>
    public string UpdatePrompted { get; set; } = "";
    /// <summary>Zuletzt im Launcher gewählter Server (auch für den Start über Steam).</summary>
    public string LastServer { get; set; } = "";
    /// <summary>Im Chat ausgeblendete Spieler (nur in diesem Launcher, der Server weiß davon nichts).</summary>
    public List<string> HiddenPlayers { get; set; } = new();
    /// <summary>Taskleiste blinkt bei einer neuen Flüsternachricht (ohne Ton).</summary>
    public bool ChatFlash { get; set; } = true;
    /// <summary>Hinweis (Punkt) bei neuen Zeilen im World-Chat.</summary>
    public bool ChatWorldHint { get; set; } = true;
    /// <summary>Flüsterverlauf auf diesem PC speichern (30 Tage).</summary>
    public bool ChatStore { get; set; } = true;
    /// <summary>Eigene Meldungen (Ticketnummer und Zugangscode), damit der Launcher Antworten anzeigen kann.</summary>
    public List<TicketRef> Tickets { get; set; } = new();
    /// <summary>Im Spiel erfolgte Umbenennungen, die die Support-Seite noch nicht bestätigt hat (werden erneut gesendet).</summary>
    public List<PendingRename> PendingRenames { get; set; } = new();
    /// <summary>Hinweise unten rechts: Freund kommt online, startet das Spiel, ist im Match, Anfrage, Erwähnung im World-Chat.</summary>
    public bool NotifyOnline { get; set; } = true;
    public bool NotifyGame { get; set; } = true;
    public bool NotifyMatch { get; set; }
    public bool NotifyRequest { get; set; } = true;
    public bool NotifyMention { get; set; } = true;
    /// <summary>Hinweise auch, während das eigene Spiel läuft (Standard: aus, damit nichts stört).</summary>
    public bool NotifyWhilePlaying { get; set; }
    /// <summary>X schließt nicht, sondern lässt den Launcher im Infobereich neben der Uhr weiterlaufen.</summary>
    public bool TrayOnClose { get; set; } = true;
    public bool MinimizeOnPlay { get; set; } = true;
    /// <summary>Beim Start mit Windows das Fenster mit Ladebildschirm öffnen (sonst nur im Infobereich).</summary>
    public bool AutostartOpen { get; set; } = true;
    /// <summary>Bewegter Hintergrund (pausiert immer, während das Spiel läuft oder der Launcher im Hintergrund ist).</summary>
    public bool AnimBackground { get; set; } = true;
    /// <summary>Freunden zeigen, wenn man in der Lounge Solitär spielt (Status über die Support-Seite).</summary>
    public bool SolitaireStatus { get; set; } = true;
    /// <summary>Anderen „abwesend“ zeigen, wenn seit 10 Minuten keine Eingabe kam.</summary>
    public bool ShowAway { get; set; } = true;
    /// <summary>Schon gezeigte Turnier-Hinweise ("open:Eintrag", "late:Eintrag"), damit nach einem Neustart nichts doppelt kommt.</summary>
    public List<string> TourNotified { get; set; } = new();
    /// <summary>Community-Funktionen der Support-Seite (Avatare, Roadmap, Solitär online, Profile, Postfach, Streams).</summary>
    public bool CommunityOnline { get; set; } = true;
    /// <summary>Hinweis zum Datenschutz beim ersten Start schon gezeigt.</summary>
    public bool PrivacyShown { get; set; }
    /// <summary>Erfolgreiche Spielstarts (für den einmaligen Hinweis auf einen Stern bei GitHub).</summary>
    public int PlayCount { get; set; }
    /// <summary>Hinweis „Stern auf GitHub“ schon gezeigt.</summary>
    public bool StarHintShown { get; set; }
    /// <summary>Belohnungen, auf die der Launcher schon hingewiesen hat.</summary>
    public List<string> SeenRewards { get; set; } = new();
    /// <summary>Mit X geschlossene Karten der Support-Seite (höchstens 50, die älteste fällt heraus).</summary>
    public List<string> DismissedCards { get; set; } = new();
    /// <summary>Geschlossene Flüster-Chats (Name klein → Zeitpunkt der letzten Nachricht beim Schließen). Neue Nachrichten öffnen sie wieder.</summary>
    public Dictionary<string, long> ClosedChats { get; set; } = new();
    public bool TrayHintShown { get; set; }
    /// <summary>Discord-Status („Spielt Ring of Elysium …“), nur mit App-ID in launcher.json.</summary>
    public bool DiscordStatus { get; set; } = true;
}

public sealed class PendingRename
{
    public string Server { get; set; } = "";
    public string Old { get; set; } = "";
    public string New { get; set; } = "";
}

public sealed class TicketRef
{
    public string Ticket { get; set; } = "";
    public string Code { get; set; } = "";
    public DateTime Created { get; set; }
    /// <summary>Zeitpunkt der zuletzt gezeigten Antwort (UTC, wie vom Server); leer = noch keine gesehen.</summary>
    public string Seen { get; set; } = "";
    public string Status { get; set; } = "";
}

public sealed class LauncherConfig
{
    public bool DownloadEnabled { get; set; }
    public string ManifestUrl { get; set; } = "";
    public string ManifestPublicKey { get; set; } = "";
    public int SteamAppId { get; set; } = 755790;
    /// <summary>Link zum öffentlichen Quellcode (leer = noch nicht veröffentlicht).</summary>
    public string SourceUrl { get; set; } = "";
    /// <summary>GitHub-Repository für die Update-Prüfung, z. B. "owner/repo" (leer = keine Prüfung).</summary>
    public string UpdateRepo { get; set; } = "";
    /// <summary>HTTPS-Adresse des News-Feeds (news.json). Leer = nur Config\news.json.</summary>
    public string NewsUrl { get; set; } = "";
    /// <summary>Einladungslink zum Discord-Server (https://discord.gg/…).</summary>
    public string DiscordUrl { get; set; } = "";
    /// <summary>Support-Seite für „Problem melden“ (HTTPS, Ordner mit api/report.php). Leer = Funktion aus.</summary>
    public string SupportUrl { get; set; } = "";
    /// <summary>Discord-Anwendungs-ID für den Discord-Status (öffentlich, kein Geheimnis). Leer = Funktion aus.</summary>
    public string DiscordAppId { get; set; } = "";
}

public sealed class NewsFeed
{
    public int Version { get; set; } = 1;
    public List<NewsItem> Items { get; set; } = new();
}

/// <summary>Ein Eintrag im News-Feed. Titel und Text je Sprache (de, en, zh, ru, ar).</summary>
public sealed class NewsItem
{
    public string Id { get; set; } = "";
    /// <summary>event, patch, maintenance oder info.</summary>
    public string Type { get; set; } = "info";
    /// <summary>Veröffentlichung (yyyy-MM-dd). Liegt sie in der Zukunft, wird der Eintrag erst ab dann angezeigt.</summary>
    public string Date { get; set; } = "";
    /// <summary>Optional: Ablaufdatum (yyyy-MM-dd), danach wird der Eintrag ausgeblendet.</summary>
    public string Until { get; set; } = "";
    public bool Pinned { get; set; }
    public Dictionary<string, string> Title { get; set; } = new();
    public Dictionary<string, string> Text { get; set; } = new();
    /// <summary>Optional: Link (nur https).</summary>
    public string Link { get; set; } = "";
    /// <summary>Optional (Events): Beginn, "yyyy-MM-dd HH:mm" in deutscher Zeit oder mit Zeitzone ("2026-12-05T20:00+01:00").</summary>
    public string Start { get; set; } = "";
    /// <summary>Optional (Events): Ende im selben Format; ohne Angabe 3 Stunden nach Beginn.</summary>
    public string End { get; set; } = "";
    /// <summary>Optional: Titelbild, relativ zum Feed (z. B. "images/event.jpg"); nur JPG/PNG bis 2 MB.</summary>
    public string Image { get; set; } = "";
}

public sealed class ServerEntry
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Region { get; set; } = "";
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public string Website { get; set; } = "";
    public string Discord { get; set; } = "";
}

public sealed class ServerList
{
    public List<ServerEntry> Servers { get; set; } = new();
}

public sealed class SteamInstall
{
    public string Path { get; init; } = "";
    public string Library { get; init; } = "";
    public bool Manual { get; init; }
    public string Display => Manual ? Services.Loc.T("su_disp_manual", Path) : Services.Loc.T("su_disp_steam", Path, Library);
}

public sealed class ReleaseManifest
{
    public string Version { get; set; } = "";
    /// <summary>Muss vom Manifest-Ersteller ausdruecklich auf true gesetzt werden (Freigabe durch Rechteinhaber).</summary>
    public bool DistributionAuthorized { get; set; }
    public string AuthorizationNote { get; set; } = "";
    public string BaseUrl { get; set; } = "";
    public List<ManifestFile> Files { get; set; } = new();
    public long TotalSize => Files.Sum(f => f.Size);
}

public sealed class ManifestFile
{
    public string Path { get; set; } = "";
    public long Size { get; set; }
    public string Sha256 { get; set; } = "";
    public string? Url { get; set; }
}

public sealed record DownloadProgress(long BytesDone, long BytesTotal, string CurrentFile, double BytesPerSecond, int FileIndex, int FileCount);
