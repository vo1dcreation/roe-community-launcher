# RoE Community Launcher 0.7

Windows-Launcher (WPF / .NET 11) für Ring of Elysium (Spielversion 2022-0.2.989.0).
Entwickelt von **vo1dhaX** – https://www.void-creation.de
Technologie, Protokoll und Server: **Barrufet** (GitHub: [mschnati](https://github.com/mschnati), [roe-os-client](https://github.com/mschnati/roe-os-client))

## Funktionen
- **Spielen:** Server- und Kontoauswahl, Sprachchat an/aus, DirectX 12, Start mit einem Klick.
- **Serverstatus:** Spieler online, Matchmaking und Matches gesamt und je Region, Suchende je Modus, alle 30 s aktualisiert.
- **Installation:** Steam-Installation erkennen und übernehmen oder über Steam installieren. Der Menüpunkt verschwindet, sobald die Installation abgeschlossen ist; der Assistent bleibt unter Einstellungen → Hilfe erreichbar.
- **Einstellungen:** Sprache (Deutsch, English, 中文, Русский), Spielordner, Firewall-Regeln, Dateiprüfung, Update-Prüfung, Konten-Backup.
- **Transparenz:** Live-Protokoll, Verbindungsdiagnose, Prüfsummen, Netzwerk-, Datei- und Systemzugriffe (siehe `TRANSPARENCY.md`).

## Neu in 0.8
- **Update per Klick:** Bei einer neuen Version fragt der Launcher beim Start nach, zeigt eine Hinweisleiste und einen Update-Knopf in der Seitenleiste. „Jetzt aktualisieren“ lädt das Paket aus den GitHub-Releases, prüft die Prüfsumme, tauscht die Programmdateien und startet neu. Bei einem Fehler bleibt die bisherige Version unverändert.
- **Modi im Serverstatus:** Suchende je Modus als Chips in jeder Region, Warteschlangen mit Wartezeit.

## Neu in 0.7
- **Neuigkeiten im Blog-Stil:** Titelbilder je Eintrag (`image`, aus `news/images`), größere Karten, Vorschaubild in der Hinweisleiste. Bilder werden zwischengespeichert und sind offline verfügbar. Anleitung: `NEWS.md`.

## Neu in 0.6
- **Start über Steam:** Knopf „Über Steam“ neben SPIELEN (Spielzeit und Steam-Overlay) bzw. Steams eigener Spielen-Knopf; einmalig eine Startoption in Steam eintragen (Einstellungen → Start über Steam).
- **Event-Countdown:** News-Einträge mit `start`/`end` erscheinen als Countdown auf der Spielen-Seite, in der Ortszeit jedes Spielers.
- **Neuigkeiten:** eigene Seite mit Events, Updates, Wartungen und Infos in fünf Sprachen, Zähler für ungelesene Einträge, Hinweisleiste auf der Spielen-Seite. Gepflegt über `news/news.json` im Repository (siehe `NEWS.md`), automatisch geprüft bei jeder Änderung.
- **Discord:** Einladung in der Seitenleiste (`discordUrl` in `launcher.json`).
- **Optik:** eigene Dialoge im Launcher-Design statt Windows-Standardfenster, einheitliche dunkle Fensterrahmen für alle Fenster, Tooltips im Design, weiche Seitenübergänge, überarbeiteter Installationsassistent.
- **Sicherheit:** Serveradressen aus nur Punkten können nicht mehr aus dem Kontenordner herausführen; Antworten des Account-Dienstes auf 64 KB begrenzt; Größenlimits für Update-, News- und Manifest-Abfragen; Rückfrage beim Schließen während eines laufenden Spiels; Hintergrundfehler werden protokolliert.

## Neu in 0.5
- Fünf Sprachen (Deutsch, Englisch, Chinesisch, Russisch, Arabisch mit Rechts-nach-links-Darstellung); Texte neutral und einheitlich formuliert. Erster Start auf Englisch, umschaltbar im Einrichtungsassistenten und in den Einstellungen.
- Neue Serverstatus-Ansicht mit großen Kennzahlen und Regionskacheln.
- Update-Prüfung über GitHub Releases (nur Hinweis mit Link, kein automatischer Download).
- Sicherheit: Der Firewall-Schritt mit Administratorrechten führt keine Skriptdatei mehr aus (Übergabe als Befehl); PowerShell wird über den festen Systempfad gestartet; leeres Server-Zertifikat wird abgelehnt; Texte vom Server werden bereinigt; Admin-Link nur nach Bestätigung; nur eine Launcher-Instanz gleichzeitig.
- Hinweis „Windows-Firewall ausgeschaltet“ ist jetzt ein zusammengefasster Hinweis statt drei Warnungen.
- Fensterrahmen unter Windows 11 bündig (kein Akzentfarben-Rand mehr).
- „Freigaben & Rechte“ entfernt; Herkunftsangaben zu vo1dhaX und Barrufet ergänzt.

## Bauen
- Visual Studio 2022/2026 mit „.NET-Desktopentwicklung“, `ROECommunityLauncher.sln`, F5.
- Release lokal: `build.cmd` (Ergebnis in `publish\ROECommunityLauncher`).
- Release offiziell: über die Pipeline, siehe `RELEASE.md`.

## Konfiguration (`ROECommunityLauncher\Config\launcher.json`)
| Feld | Bedeutung |
|---|---|
| `newsUrl` | HTTPS-Adresse von `news/news.json`, z. B. über raw.githubusercontent.com. Leer = nur `Config\news.json`. |
| `discordUrl` | Discord-Einladung (nur `https://discord.gg/…`). |
| `updateRepo` | GitHub-Repository für die Update-Prüfung, z. B. `vo1dcreation/roe-community-launcher`. Leer = keine Prüfung. |
| `sourceUrl` | Link zum öffentlichen Quellcode (Transparenz-Seite). |
| `downloadEnabled`, `manifestUrl`, `manifestPublicKey` | Spiel-Download über signiertes Manifest. Standard: aus. |
| `steamAppId` | 755790 |
| `serverListUrl` | Optionale Remote-Serverliste (HTTPS). |

Texte: `ROECommunityLauncher\Services\Strings.cs` (je Sprache ein Wörterbuch, gleiche Schlüssel).

## Lizenz
GNU General Public License v3.0 (siehe `LICENSE`), wie das Projekt von Barrufet ([mschnati/roe-os-client](https://github.com/mschnati/roe-os-client)), dessen Join-Logik der Launcher nach C# portiert und dessen Sprachchat-DLL er mitliefert.
Ring of Elysium und zugehörige Marken gehören ihren jeweiligen Rechteinhabern; dies ist ein nicht-kommerzielles Community-Projekt ohne Verbindung zu ihnen.

