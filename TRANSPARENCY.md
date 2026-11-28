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
| Gewählter Server, Port 8002, TLS 1.2, festes Zertifikat | Konten, Anmeldung, Serverstatus | `Roe/AccountClient.cs` |
| DNS | Namensauflösung | `Roe/PlayService.cs` |
| Diagnose (nur auf Klick) | Ping und TCP 443 zum selben Host | `Roe/Activity.cs` |
| api.github.com (nur wenn `updateRepo` gesetzt) | Neueste Version abfragen | `Services/UpdateService.cs` |
| github.com (nur nach Bestätigung) | Update laden: `ROECommunityLauncher-<Version>-win-x64.zip` und `SHA256SUMS.txt`, ausschließlich aus den Releases dieses Repositorys; Prüfsummenkontrolle, dann Austausch der Programmdateien und Neustart | `Services/UpdateInstaller.cs` |
| `newsUrl` (nur wenn gesetzt) | News-Feed laden: Text und Titelbilder (JPG/PNG, max. 2 MB) nur aus dem Ordner des Feeds, keine Skripte; beim Start und alle 15 Minuten | `Services/NewsService.cs` |
| Browser / Steam (nur auf Klick) | Websites, Discord, Links aus Neuigkeiten (nur https), Admin-Seite (mit Bestätigung), `steam://` | `MainWindow.xaml.cs`, `SetupWindow.xaml.cs` |
| Spiel-Download | Standard **aus**; nur HTTPS, signiertes Manifest | `Services/DownloadService.cs` |

Keine Telemetrie, keine Werbung, keine weiteren Verbindungen.

## Dateien
- `%APPDATA%\roe-join\`: Konten, Zertifikat je Server, Sicherungen der Sprachchat-DLL, Cache der Dateiprüfung.
- `%APPDATA%\roe-join.json`: Einstellungen (kompatibel mit dem Skript von Barrufet).
- `%APPDATA%\ROECommunityStarter\`: Launcher-Einstellungen, `launcher.log`, `news.cache.json` und `news-images\` (letzter News-Stand und Titelbilder, nach 90 Tagen gelöscht).
- `%LOCALAPPDATA%\ROECommunityLauncher\update\`: vorübergehend während eines Updates, wird beim nächsten Start gelöscht. Im Programmordner liegen nach einem Update kurz `*.old`-Dateien (vorherige Version), die beim Neustart entfernt werden.
- `%TEMP%\.net\ROECommunityLauncher\`: Die .NET-Laufzeit entpackt hier beim Start die Grafik-Bibliotheken von WPF aus der EXE (Einzeldatei-Programm ab 0.9). Inhalt ist Teil der geprüften EXE.
- Programmordner: einmalig nach dem Update von 0.8 auf 0.9 werden die nicht mehr benötigten Laufzeitdateien der alten Ordnerstruktur entfernt (nur `*.dll`, `*.pdb`, Laufzeit-`*.json` und Laufzeit-Sprachordner in der obersten Ebene; `Config\` und `tools\` bleiben). (`Services/UpdateInstaller.cs`)
- Spielordner: nur `GCloudVoice.dll` (während des Spiels ersetzt) und `roe-join-backup\` (Original). Alles andere wird nur gelesen.

## Systemänderungen
- **Firewall-Regeln (optional):** `ROE2022-join-<ID>-…`, ausgehend, blockierend, für die Programme des Spielordners, gültig für alle Adressen außer diesem Computer und den vertrauenswürdigen Servern. Der Administrator-Schritt wird als Befehl übergeben (`-EncodedCommand`); es wird keine Skriptdatei angelegt oder ausgeführt. Entfernen: Einstellungen → Alle Regeln entfernen. (`Roe/FirewallService.cs`)
- **Sprachchat:** Original-DLL sichern, ersetzen, nach dem Spiel wiederherstellen (nach Absturz beim nächsten Start). (`Roe/VoiceService.cs`)
- **Spielstart:** `Europa_Client.exe -language=en -garena -uid=<ID> -server=<IP>:8001`

## Unabhängig prüfen
- Prüfsummen und Build-Bescheinigung jedes Releases (siehe `RELEASE.md`).
- Netzwerkverkehr mit Wireshark oder der Protokollierung der Windows-Firewall.
- Selbst bauen mit `build.cmd`.

## Grenzen
- Die Sprachchat-DLL ist eine Binärdatei; ihr Quellcode liegt nicht in diesem Projekt.
- Unterstützt wird ausschließlich die Spielversion 2022-0.2.989.0.
