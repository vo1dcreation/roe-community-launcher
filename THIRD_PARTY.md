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
`Assets/logo.png` (Seitenleiste), `Assets/splash-logo.png` (Ladebildschirm), `Assets/app.ico` (Programmsymbol) , `Assets/wallpaper.jpg` (Ladebildschirm, Einrichtung und Standard-Titelbild im Profil), `Assets/Scene/*` (animierter Hintergrund), `Assets/lounge/*.jpg` (Spielgrafiken der Lounge) und `Assets/Banners/*.jpg` (Titelbilder im Spielerprofil) sind das RoE-OS-Design, © vo1dhaX. Sie sind wie die Avatare von der GPL-3.0 des Quellcodes ausgenommen und nur zur Verwendung im RoE Community Launcher bestimmt.
Im Logo stecken die Schriften „Feature“ (nur nicht kommerziell, funtypefonts.com) und Russo One (SIL Open Font License), jeweils als Pfade, nicht als Schriftdatei.
„Ring of Elysium“ ist eine Marke von Tencent; RoE OS ist ein nicht kommerzielles Community-Projekt.

## Sofia Sans Condensed
Schrift der Oberfläche (`ROECommunityLauncher/Assets/Fonts/RoELauncherSans-*.ttf`), eingebettet; geänderte Fassung: feste Schnitte aus der variablen Schrift, umbenannt in „RoE Launcher Sans“.
Von Lettersoup – https://github.com/lettersoup/Sofia-Sans · Lizenz: SIL Open Font License 1.1 (siehe `Assets/Fonts/SofiaSans-LICENSE.txt`).
Für Zeichen, die sie nicht enthält (z. B. Chinesisch, Arabisch), werden die Schriften aus Windows verwendet.

## Font Awesome Free 6.7.2
Symbole in Navigation und Knöpfen (`ROECommunityLauncher/Assets/Fonts/fa-solid-900.otf`, `fa-brands-400.otf`), eingebettet als Schrift.
Von Fonticons, Inc. – https://fontawesome.com · Lizenz: Symbole CC BY 4.0, Schriftdateien SIL Open Font License 1.1 (siehe `Assets/Fonts/FontAwesome-LICENSE.txt`).
Markensymbole (Discord, Steam, Twitch, YouTube, TikTok, X, Instagram) gehören ihren jeweiligen Inhabern und werden nur als Verweis auf den jeweiligen Dienst genutzt.

## flag-icons
Flaggen für Herkunft und Sprachen im Spielerprofil (`ROECommunityLauncher/Assets/Flags/*.png`, aus den SVG-Dateien in 48 × 36 Pixel umgerechnet).
Von Panayiotis Lipiridis und Mitwirkenden – https://github.com/lipis/flag-icons · Lizenz: MIT (siehe `Assets/Flags/LICENSE-flag-icons.txt`).
