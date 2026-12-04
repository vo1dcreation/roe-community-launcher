# Transparenz

Dieselben Angaben zeigt die Seite **Transparenz** im Launcher, dort mit Pfaden, Prüfsummen und Live-Protokoll aus dem laufenden Programm.

## Herkunft
- Launcher: **vo1dhaX** (https://www.void-creation.de). Unabhängiges Community-Projekt, nicht mit Tencent oder den Entwicklern des Spiels verbunden.
- Protokoll, Beitrittslogik und Server: **Barrufet** (GitHub: mschnati, https://github.com/mschnati/roe-os-client). Der Launcher setzt diese Logik in C# um und bleibt mit ihren Dateiformaten kompatibel.
- Sprachchat-DLL: aus dem Projekt von Barrufet, unverändert. SHA-256 in `THIRD_PARTY.md`.

## Netzwerkverbindungen
| Ziel | Zweck | Quellcode |
|---|---|---|
| Gewählter Server, Port 8001 | Spielverbindung (durch das Spiel), Erreichbarkeitsprüfung, Namensanmeldung (`ROE-NAME`) bei Servern ohne Account-Dienst | `Roe/PlayService.cs`, `Roe/AccountClient.cs` |
| Gewählter Server, Port 8002, TLS 1.2, festes Zertifikat | Konten, Anmeldung, Serverstatus (Spielen-Seite alle 15 s, nicht bei minimiertem Fenster; während das Spiel läuft alle 30 s `INFO` und `STATS` für die Anzeige im Launcher). Im Handshake wird wie in Barrufets Skript der Name `roe-os.de` genannt (Internetfilter verwerfen den früheren Namen `roe_server`); vertraut wird nur dem gespeicherten Zertifikat. **Freunde und Chat** (nur Server mit `friends=1`/`chat=1` und nur mit gewähltem Konto): `FRIENDS`, `FRIEND`, `SAY`, `CHAT` mit dem Token des Kontos. Bei offener Seite oder Freundesleiste Freunde alle 10 s und Chat alle 3 s, sonst Chat alle 25 s (damit Flüsternachrichten ankommen und die Taskleiste blinken kann; der Server zählt den Launcher 30 s als „offen“) und Freunde alle 20 s, solange Hinweise eingeschaltet sind (sonst alle 60 s und nicht bei minimiertem Fenster). Das gilt auch, wenn der Launcher im Infobereich neben der Uhr weiterläuft. World-Nachrichten bleiben nur im Speicher. Flüsternachrichten werden auf Wunsch lokal gespeichert (siehe unten). | `Roe/AccountClient.cs`, `Roe/SocialClient.cs` |
| DNS | Namensauflösung | `Roe/PlayService.cs` |
| Diagnose (nur auf Klick) | Ping und TCP 443 zum selben Host | `Roe/Activity.cs` |
| api.github.com (nur wenn `updateRepo` gesetzt) | Neueste Version abfragen | `Services/UpdateService.cs` |
| Support-Seite (`supportUrl`, nur auf Klick „Problem melden“ und nach Bestätigung) | Bericht: Kategorie, Beschreibung, optionale Kontaktangabe, Windows-/Launcher-Version, Einstellungen (DX12, Sprachchat, Firewall), optional die letzten 300 Protokollzeilen und die Verbindungsdiagnose. Vorher vollständig in der Vorschau sichtbar; Benutzername und 64-stellige Schlüssel werden entfernt. | `Services/ReportService.cs` |
| Support-Seite (`supportUrl`), nur nach einer eigenen Meldung | Beim Start, alle 5 Minuten und beim Zurückkehren ins Fenster (höchstens alle 2 Minuten) Ticketnummer und Zugangscode der eigenen Meldungen (höchstens 10) an `api/ticket-status.php`; zurück kommen nur Status und Antworttext. Endet nach 60 Tagen oder sobald die Antwort auf ein geschlossenes Ticket gelesen ist. Nummer und Code stehen in den Launcher-Einstellungen (`Tickets`). | `MainWindow.Tickets.cs`, `Services/ReportService.cs` |
| Gewählter Server, Port 8001 (nur Verbindungsaufbau) | Antwortzeit („Ping“) alle 15 Sekunden, solange die Spielen-Seite offen ist: Es wird nur eine TCP-Verbindung auf- und wieder abgebaut, ohne Daten zu senden. | `MainWindow.Events.cs` |
| Support-Seite (`supportUrl`), `api/streams.php` und `cache/twitch/*.jpg` | Twitch-Livestreams „Ring of Elysium“: Liste und Vorschaubilder alle 2½ Minuten (nicht bei minimiertem Fenster). Die Support-Seite fragt Twitch serverseitig ab; der Launcher verbindet sich nicht mit Twitch. Ein Klick auf einen Stream öffnet twitch.tv im Browser. | `Services/StreamService.cs` |
| github.com (nur nach Bestätigung) | Update laden: `SHA256SUMS.txt` mit `SHA256SUMS.txt.sig`, dann `ROECommunityLauncher-<Version>-windows.zip`, ausschließlich aus den Releases dieses Repositorys. Die Prüfsummen müssen vom Herausgeber signiert sein (ECDSA P-256, öffentlicher Schlüssel fest im Launcher, privater Schlüssel nicht auf GitHub); erst dann Prüfsummenkontrolle, Austausch der Programmdateien und Neustart | `Services/UpdateInstaller.cs` |
| `newsUrl` (nur wenn gesetzt) | News-Feed laden: Text und Titelbilder (JPG/PNG, max. 2 MB) nur aus dem Ordner des Feeds, keine Skripte; beim Start und alle 15 Minuten | `Services/NewsService.cs` |
| Support-Seite (`supportUrl`), `api/faq.php` | Häufige Fragen beim Öffnen von „Problem melden“ (höchstens alle 10 Minuten). Es wird nichts gesendet außer der Anfrage selbst. | `Services/FaqService.cs` |
| Support-Seite (`supportUrl`), `api/avatar.php` | Welchen Avatar die gerade angezeigten Spieler gewählt haben: Servername und bis zu 100 Spielernamen, gebündelt, 10 Minuten zwischengespeichert. Beim Ändern des eigenen Avatars zusätzlich Avatar-ID und ein Fingerabdruck (SHA-256 aus festem Präfix, Server und Kontoschlüssel); der Kontoschlüssel selbst wird nie gesendet. Die Bilder sind im Launcher enthalten (`Assets/Avatars`). | `Services/AvatarService.cs`, `AvatarWindow.xaml.cs` |
| `cdn.discordapp.com` (optional) | Nur wenn ein Spieler sein Discord-Bild als Avatar nutzt: Laden dieses Bildes (höchstens 512 KB, nur im Speicher). Die Verknüpfung läuft im Browser über discord.com und die Support-Seite (OAuth2, nur „identify“); gespeichert werden Discord-ID und Bildkennung, kein Zugangsschlüssel. „Verknüpfung lösen“ löscht beides. | `Services/AvatarService.cs` |
| Browser / Steam (nur auf Klick) | Websites, Discord, Links aus Neuigkeiten (nur https), Admin-Seite (mit Bestätigung), `steam://` | `MainWindow.xaml.cs`, `SetupWindow.xaml.cs` |
| Spiel-Download | Standard **aus**; nur HTTPS, signiertes Manifest | `Services/DownloadService.cs` |

Keine Telemetrie, keine Werbung, keine weiteren Verbindungen.

## Dateien
- `%APPDATA%\roe-join\`: Konten, Zertifikat je Server, Sicherungen der Sprachchat-DLL, Cache der Dateiprüfung.
- `%APPDATA%\roe-join.json`: Einstellungen (kompatibel mit dem Skript von Barrufet).
- `%APPDATA%\ROECommunityStarter\`: Launcher-Einstellungen, `launcher.log`, `news.cache.json` und `news-images\` (letzter News-Stand und Titelbilder, nach 90 Tagen gelöscht).
- `%APPDATA%\ROECommunityStarter\chat\`: Flüsterverlauf, eine Datei je Server und Konto (Name: SHA-256-Kürzel), höchstens 1000 Zeilen und 30 Tage. Nur wenn unter Einstellungen → Chat eingeschaltet (Standard: an); Ausschalten oder „Verlauf löschen“ entfernt den Ordner. Wird nirgendwohin gesendet. (`Services/ChatHistory.cs`)
- Im Chat ausgeblendete Spieler stehen nur in den Launcher-Einstellungen (`HiddenPlayers`); der Server erfährt davon nichts. Eine gemeldete Chat-Nachricht geht nur nach Vorschau und Zustimmung über „Problem melden“ an das Support-Team.
- `launcher.log` wird ab 2 MB zu `launcher.old.log` (nur eine Vorgängerdatei); die Live-Protokolle im Fenster behalten die letzten 400 Zeilen. Bei minimiertem Fenster fragt der Launcher keine Serverzahlen ab; während das Spiel läuft, fragt er alle 30 Sekunden `INFO` und `STATS` beim gewählten Server ab (nur Zahlen, keine Kontodaten).
- `%LOCALAPPDATA%\ROECommunityLauncher\update\`: vorübergehend während eines Updates, wird beim nächsten Start gelöscht. Im Programmordner liegen nach einem Update kurz `*.old`-Dateien (vorherige Version). Beim Neustart werden genau die Dateien entfernt, die das Update umbenannt hat (Liste in `update-old-files.txt`), sonst keine `*.old`-Dateien. Nicht mehr benutzte .NET-Versionsordner unter `runtime\` werden ebenfalls entfernt.
- Programmordner: Die .NET-Laufzeit liegt ab 0.9.1 in `runtime\` (unverändert von Microsoft, geladen über dot.net in der Pipeline). Nach einem Update von 0.8 werden einmalig die nicht mehr benötigten Laufzeitdateien in der obersten Ebene entfernt (`*.dll`/`*.pdb` außer `ROECommunityLauncher.dll`, `createdump.exe`, Laufzeit-Sprachordner; `Config\`, `runtime\` und `tools\` bleiben). (`Services/UpdateInstaller.cs`)
- Spielordner: nur `GCloudVoice.dll` (während des Spiels ersetzt), `roe-join-backup\` (Original) und die leere Datei `FileDriven\_GM_CONTROL_` (während des Spiels, damit Enter den Chat öffnet; wie in Barrufets Skript, eine schon vorhandene bleibt, ein Eintrag unter `%APPDATA%\roe-join\chat-marker\` sorgt fürs Aufräumen nach einem Absturz). Alles andere wird nur gelesen. (`Roe/ChatMarker.cs`)

## Systemänderungen
- **Firewall-Regeln (optional):** `ROE2022-join-<ID>-…`, ausgehend, blockierend, für die Programme des Spielordners, gültig für alle Adressen außer diesem Computer und den vertrauenswürdigen Servern. Der Administrator-Schritt kommt nur, wenn noch keine Regeln da sind oder der gewählte Server (samt den von ihm gelisteten Adressen) mit den vorhandenen Regeln gesperrt wäre; weichen nur Extras ab (eine .exe mehr oder weniger, eine nicht mehr nötige Adresse, Regeln von `join-roe-os.cmd`), bleiben die Regeln unverändert. Er wird als Befehl übergeben (`-EncodedCommand`); es wird keine Skriptdatei angelegt oder ausgeführt. Entfernen: Einstellungen → Alle Regeln entfernen. Die Regeln werden lesend per PowerShell abgefragt; ist die Firewall-Funktion aus und sind keine Regeln mehr vorhanden, entfällt diese Abfrage (Merker unter `%APPDATA%\ROECommunityStarter\firewall\`). (`Roe/FirewallService.cs`, `Roe/PlayService.cs`)
- **Sprachchat:** Original-DLL sichern, ersetzen, nach dem Spiel wiederherstellen (nach Absturz beim nächsten Start). (`Roe/VoiceService.cs`)
- **Start über Steam (optional, von Hand):** Der Launcher ändert keine Steam-Einstellungen; er liest nur `Steam\userdata\*\config\localconfig.vdf`, um anzuzeigen, ob die Startoption eingetragen ist. Der Knopf „Über Steam“ ruft `steam://rungameid/755790` auf und beendet den Launcher, damit die von Steam gestartete Instanz übernimmt. Er zeigt nur die Zeile `"<Launcher>" --steam %command%`, die man selbst in die Startoptionen einträgt; Steams Spielbefehl wird dabei ignoriert. (`MainWindow.Events.cs`)
- **Mit Windows starten (optional, Standard: aus):** Eintrag `RoE Community Launcher` unter `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` mit `"<Launcher>" --tray` (nur dieser Benutzer, ohne Adminrechte). Ausschalten entfernt ihn. (`Services/TrayIcon.cs`)
- **Infobereich (optional, Standard: an):** Das X in der Titelleiste lässt den Launcher neben der Uhr weiterlaufen, damit Nachrichten, Hinweise und Ticket-Antworten ankommen. Beenden über Rechtsklick auf das Symbol. Hinweise erscheinen als kleine Fenster unten rechts, ohne Ton und ohne Netzverkehr. (`Services/TrayIcon.cs`, `Services/Toast.cs`)
- **Discord-Status (optional, Standard: an, nur mit `discordAppId` in `launcher.json`):** Läuft Discord auf diesem PC, spricht der Launcher über die lokale Schnittstelle `\\.\pipe\discord-ipc-N` mit dem Discord-Programm und übergibt nur „In the launcher“ oder „In game“, den Servernamen, die Startzeit und zwei Links (Discord-Einladung, Launcher-Download). Der Launcher baut dafür keine Internetverbindung auf; Discord zeigt den Status den eigenen Freunden. (`Services/DiscordPresence.cs`)
- **Zweiter Start:** Läuft der Launcher bereits, gibt ein zweiter Start ihm nur ein benanntes Windows-Signal (`Local\ROECommunityLauncher.*`, ohne Daten) und beendet sich. (`App.xaml.cs`)
- **Spielstart:** `Europa_Client.exe -language=en -garena -uid=<ID> -server=<IP>:8001`

## Unabhängig prüfen
- Prüfsummen und Build-Bescheinigung jedes Releases (siehe `RELEASE.md`).
- Netzwerkverkehr mit Wireshark oder der Protokollierung der Windows-Firewall.
- Selbst bauen mit `build.cmd`.

## Grenzen
- Die Sprachchat-DLL ist eine Binärdatei; ihr Quellcode liegt im Projekt von Barrufet (https://github.com/mschnati/roe-os-client, Ordner `voice`).
- Unterstützt wird ausschließlich die Spielversion 2022-0.2.989.0.
