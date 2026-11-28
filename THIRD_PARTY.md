# Komponenten Dritter

## Protokoll, Beitrittslogik und Server – Barrufet (mschnati)
Quelle: https://github.com/mschnati/roe-os-client
Der Launcher setzt die Logik von `join-roe-os.cmd` (einschließlich der Erweiterung um Suchende je Modus) in C# um:
Account-Protokoll mit festem Zertifikat, Anmeldung, Firewall-Regeln, Sprachchat-Austausch, Dateiprüfung, Konten-Backup.
Dateiformate (`roe-join.json`, `accounts.json`, `server.pin`, `backup.json`) und Firewall-Gruppen (`ROE2022-*`) sind kompatibel.

## Mitgelieferte Datei
| Datei | Quelle | SHA-256 |
|---|---|---|
| `tools/voice/GCloudVoice.dll` | Projekt von Barrufet (Eigenbau „roe_server voice“, nicht die Originaldatei des Spiels) | `a5f1112a8f282c390348bbca7ce2d8056d017d6397a5919343deb55d39474b82` |

## Grafiken
`Assets/logo.png`, `Assets/emblem.png`, `Assets/app.ico` und `Assets/wallpaper.jpg` zeigen Logo bzw. Bildmaterial von Ring of Elysium.
Die Rechte liegen beim Rechteinhaber des Spiels. Vor einer öffentlichen Verteilung die Nutzung klären oder durch eigene Grafiken ersetzen.

## Schrift
Eurostile wird verwendet, wenn sie auf dem Computer installiert ist (lizenzpflichtig, nicht enthalten); sonst Bahnschrift bzw. Segoe UI aus Windows.

## Font Awesome Free 6.7.2
Symbole in Navigation und Knöpfen (`ROECommunityLauncher/Assets/Fonts/fa-solid-900.otf`, `fa-brands-400.otf`), eingebettet als Schrift.
Von Fonticons, Inc. – https://fontawesome.com · Lizenz: Symbole CC BY 4.0, Schriftdateien SIL Open Font License 1.1 (siehe `Assets/Fonts/FontAwesome-LICENSE.txt`).
Markensymbole (Discord, Steam) gehören ihren jeweiligen Inhabern und werden nur als Verweis auf den jeweiligen Dienst genutzt.

