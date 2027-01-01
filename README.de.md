# RoE Community Launcher (Deutsch)

[English](README.md) · **Deutsch** · [العربية](README.ar.md)


Windows-Launcher für **Ring of Elysium** auf den Community-Servern (Spielversion 2022-0.2.989.0).
Entwickelt von **vo1dhaX** – https://www.void-creation.de
Technologie, Protokoll und Server: **Barrufet** (GitHub: [mschnati](https://github.com/mschnati), [roe-os-client](https://github.com/mschnati/roe-os-client))
Community: [Discord](https://discord.gg/ringofelysium)

> *English:* A Windows launcher that connects Ring of Elysium (Steam version 2022-0.2.989.0) to the community servers. Download the latest release, unzip it into an empty folder and start `ROECommunityLauncher.exe`. The launcher is available in English, German, Chinese, Russian and Arabic.

## Herunterladen und starten

[Code signing policy](#code-signing-policy) · [Transparenz](TRANSPARENCY.md)
1. Unter [Releases](https://github.com/vo1dcreation/roe-community-launcher/releases/latest) die Datei `ROECommunityLauncher-<Version>-windows.zip` laden.
2. In einen **eigenen, leeren Ordner** entpacken (nicht unter „Programme“).
3. `ROECommunityLauncher.exe` starten. Der Assistent übernimmt eine vorhandene Steam-Installation von Ring of Elysium.

Es muss nichts installiert werden; die .NET-Laufzeit liegt im Unterordner `runtime\`. Neue Versionen installiert der Launcher danach per Klick.
Wer von 0.8 oder älter kommt, entpackt einmalig in einen neuen Ordner; Konten und Einstellungen bleiben erhalten (sie liegen in `%APPDATA%`).

Inhalt des Ordners:
```
Config\        Server, Einstellungen, mitgelieferte News
runtime\       .NET-Laufzeit von Microsoft
tools\         Sprachchat-DLL (von Barrufet)
ROECommunityLauncher.exe   ← starten
ROECommunityLauncher.dll / .deps.json / .runtimeconfig.json
LICENSE.txt
```

## Funktionen
- **Spielen:** Server- und Kontoauswahl, Sprachchat, DirectX 12, Start mit einem Klick.
- **Start über Steam:** Knopf „Über Steam“ neben SPIELEN oder Steams eigener Spielen-Knopf. Steam zählt die Spielzeit, der Launcher bleibt offen. Dafür einmalig die Startoption aus *Einstellungen → Start über Steam* in Steam eintragen.
- **Serverstatus:** Spieler online, im Matchmaking und in Matches – gesamt und je Region, Suchende je Modus, Warteschlangen mit Wartezeit; alle 15 Sekunden aktualisiert.
- **Neuigkeiten:** Blog mit Titelbildern für Events, Updates, Wartungen und Infos; Hinweis auf der Spielen-Seite.
- **Event-Countdown:** Playtests und Events erscheinen als Countdown auf der Spielen-Seite, in der Ortszeit jedes Spielers.
- **Update per Klick:** Download aus den GitHub-Releases, Signatur des Herausgebers und Prüfsumme werden geprüft, Austausch und Neustart. Bei einem Fehler bleibt die bisherige Version unverändert.
- **Fünf Sprachen:** Englisch (Standard beim ersten Start), Deutsch, Chinesisch, Russisch, Arabisch (von rechts nach links).
- **Sicherheit:** optionale Firewall-Regeln (das Spiel erreicht nur vertrauenswürdige Server), Prüfung veränderter Spieldateien, festes Server-Zertifikat, Konten-Backup.
- **Freunde und Chat:** Freundesliste mit Status (offline, Lobby, sucht, Custom-Raum, Match mit Karte und Modus), Freunde hinzufügen, entfernen, Anfragen annehmen; World-Chat und Flüstern, dasselbe wie im Spiel. Spieler im Chat ausblenden (nur lokal) und Nachrichten melden. Auf Servern, die das anbieten (Barrufets roe_server ab 01.12.2026).
- **Chat im Spiel:** Für Konten, denen der Server den Chat im Spiel erlaubt (GM, Moderator, Admin, Betreiber; Abfrage `GMCHAT`), liegt während des Spiels die Datei `FileDriven\_GM_CONTROL_` im Spielordner, damit Enter den Chat öffnet (wie in Barrufets Skript).
- **Raum-Editor:** Konten mit Editor-Rolle öffnen Barrufets Custom-Room-Editor per Knopf; Admin-Seite und Editor öffnen sich in der Sprache des Launchers.
- **Twitch-Livestreams:** Die vier meistgesehenen Ring-of-Elysium-Streams auf der Spielen-Seite, alle auf der Seite *Streams* – ein Klick öffnet den Stream im Browser.
- **Problem melden:** *Einstellungen → Hilfe → Problem melden* schickt nach Vorschau und Zustimmung einen Bericht (optional mit Protokoll und Verbindungsdiagnose) an das Support-Team; Spieler erhalten Ticketnummer und Code für die Antwort.
- **Transparenz:** Live-Protokoll, Verbindungsdiagnose, Prüfsummen und alle Netzwerk-, Datei- und Systemzugriffe im Launcher und in [`TRANSPARENCY.md`](TRANSPARENCY.md).

## Neuigkeiten pflegen
Die News kommen aus [`news/news.json`](news/news.json) in diesem Repository und erscheinen ohne neues Release bei allen Spielern. Anleitung mit Vorlagen (auch für Playtests mit Countdown): [`NEWS.md`](NEWS.md).

## Versionen
| Version | Neu |
|---|---|
| 0.18 | Freunde und Chat (World und Flüstern), Chat im Spiel mit Enter, Knopf für Barrufets Raum-Editor, Admin-Seite in der Launcher-Sprache |
| 0.19 | Freundesleiste (von jeder Seite erreichbar, nach Status gruppiert, Suche), Seite heißt jetzt Freunde, größeres Fenster mit voller Breite für News/Streams/Einstellungen, Feedback-Kategorie in Problem melden, Update-Fortschritt auch in den Einstellungen |
| 0.20 | Chat als Sprechblasen (eigene rechts mit „Du“), Hinweis bei neuen World-Nachrichten, Taskleiste blinkt bei Flüsternachrichten (ohne Ton), Flüsterverlauf lokal gespeichert (30 Tage, abschaltbar) |
| 0.20.1 | Verständliche Meldung bei nicht gefundener Serveradresse (in allen Sprachen), Hinweis auf eigene Launcher anderer Communitys, Prüfung beim Hinzufügen eines Servers, keine Dauer-Abfrage unbekannter Namen |
| 0.21 | Antworten auf eigene Meldungen erscheinen im Launcher (Hinweis in der Seitenleiste, Abfrage mit Ticketnummer und Code) |
| 0.21.1 | Antworten kommen schneller an: Abfrage alle 5 Minuten und beim Zurückkehren ins Fenster statt stündlich |
| 0.22 | Hinweise unten rechts (Freund online, Spielstart, Match, Anfrage, Erwähnung), Erwähnungen im World-Chat hervorgehoben, Discord-Status, Infobereich neben der Uhr, Autostart, häufige Fragen unter „Problem melden“, Hinweis bei Server-Neustart, großer Knopf „Raum-Editor“ neben „Spielen“, neues Programmsymbol, Administratorabfrage für die Firewall nur noch, wenn der Server sonst gesperrt wäre |
| 0.23 | Avatare (24 Motive © vo1dhaX, Auswahl über die Support-Seite gespeichert, automatischer Avatar ohne Auswahl), optional Discord-Profilbild, neue Hinweis-Kärtchen, Freundesleiste und Titelleiste aufgeräumt, Firewall-Regeln: nach fehlgeschlagenem Anlegen einmalige Rückfrage (ausschalten oder 7 Tage Ruhe) statt Meldung bei jedem Start |
| 0.23.1 | World-Chat bleibt nach einem Neustart des Launchers sichtbar (Verlauf auf Wunsch lokal: World 7 Tage, Flüstern 30 Tage), Chat im Spiel mit Enter auch beim Start über Steam (das Steam-Overlay fing Enter ab) |
| 0.23.2 | Spielmodus: Launcher minimiert sich beim Spielstart (abschaltbar), während des Spiels keine Serverzahlen und Freunde/Chat nur jede Minute (gegen kurze Ruckler auf schwächeren PCs); Autostart korrigiert seinen Eintrag selbst, wenn der Launcher verschoben wurde |
| 0.24 | Matches je Region (laufend, Räume, Custom-Räume, Suchen), Rangliste (Solo/Squad, TPP/FPP, Wertung/Kills/Platzierung, Seasons, Suche, eigene Platzierung) über die öffentliche Schnittstelle des Servers, Roadmap mit Bugs & Ideen, Abstimmung und Kommentaren |
| 0.25 | Neues Design RoE OS: Logo in der Seitenleiste, neues Programmsymbol, neuer Hintergrund und ein Ladebildschirm mit leichtem Schneesturm beim Start |
| 0.25.4 | Kein schwarzes Fenster mehr nach dem Start mit Windows, nach dem Ruhezustand oder nach einem Bildschirmwechsel; Einstellungen in Reitern (Allgemein, Spiel, Benachrichtigungen & Chat, Updates, Konten & Hilfe); „Über Steam spielen“ im Menü im Infobereich; „Nach Updates suchen“ öffnet den Reiter Updates und zeigt das Ergebnis an |
| 0.25.5 | Start mit Windows: Das Fenster wird erst beim Öffnen gezeichnet (vorher konnte es nach dem Hochfahren schwarz bleiben), mit Wächter, der die Grafik bei Bedarf neu anlegt oder den Launcher einmal neu startet |
| 0.25.6 | Start mit Windows öffnet wieder das Fenster mit Ladebildschirm, sobald Windows bereit ist (abschaltbar: dann nur im Infobereich) |
| 0.25.7 | Während des Spiels aktualisiert sich der Launcher, sobald man ihn nach vorn holt (Alt+Tab); Aktualisieren-Knöpfe gehen immer. Im Hintergrund bleibt er im Spiel weiter ruhig |
| 0.25.8 | Matches: die drei Kacheln oben (Online, Queue, Matches) sind gleich hoch und gleich breit |
| 0.25.9 | Symbole in Knöpfen mittig (Freundesliste, Senden, Aktualisieren, Pfeil, Reiter), Raum-Editor-Knopf optisch mittig, Knöpfe in der Seitenleiste abgerundet |
| 0.25.10 | Minimieren und Schließen oben rechts mit abgerundetem Hover |
| 0.25.11 | News-Kacheln neu (Titelbild mit Typ, gleich hoch, Knopf „Weiterlesen“, Datum), Artikel mittig und breiter mit ganzem Titelbild, schmalere Scrollleisten |
| 0.25.12 | Symbole und Schrift in Knöpfen und Reitern auf einer Linie, Inhalt der Knöpfe optisch mittig |
| 0.25.13 | Knopfinhalte wieder exakt mittig, Abstand zwischen Scrollleiste und Freundesliste bzw. Chat, Symbole in den Reitern 1 px tiefer |
| 0.25.14 | Startseite: Regionen zum Aufklappen mit laufenden Matches, Custom-Lobbys (Modus, Füllstand) und Suchenden; Marke bei laufenden Custom-Lobbys |
| 0.25.15 | Flüster-Chats lassen sich mit × schließen (Verlauf bleibt, neue Nachrichten öffnen sie wieder) |
| 0.25.16 | Hinweis beim Start direkt aus dem ZIP/RAR-Archiv (statt späterem Absturz) |
| 0.26 | Lounge mit Solitär: Tages-Challenge mit garantiert lösbaren Karten, freies Spiel, Ziehen und Ablegen, Statistik (lokal) |
| 0.26.1 | Startseite lädt die Matches und Custom-Lobbys der Regionen sofort beim Öffnen statt erst nach einigen Sekunden |
| 0.27 | Lounge als Spieleübersicht mit Minesweeper im RoE-Stil (drei Schwierigkeiten, Bestzeiten lokal). Solitär mit anderen: Tages-Bestenliste je Server (Züge werden auf der Support-Seite nachgespielt), „Spielt Solitär“ in der Freundesliste (abschaltbar), Herausforderungen per Flüstern, Eintrag im Menü neben der Uhr |
| 0.27.1 | Seitenleiste mit Metall-Logo, Schriftzug und Stahl-Linie. Updates ohne Selbst-Umbenennen der laufenden Programmdatei (vermeidet Fehlalarme mancher Virenscanner): die neue, geprüfte Version kopiert sich nach dem Beenden der alten in den Programmordner |
| 0.27.2 | Fenster 40 px höher (1440 × 900), damit die Seitenleiste mit Metall-Logo und Lounge-Eintrag genug Platz hat |
| 0.27.3 | Liegengebliebene `*.old`-Dateien älterer Updates (z. B. in `runtime\`) werden bei jedem Start entfernt, nur Dateien des Launchers selbst |
| 0.28 | Spielerprofile mit Titelbild (30 Motive), Herkunft (Flaggen), Sprachen, „Über mich“, Social-Links, Statistik aus der Rangliste und Solitär-Werten; eigenes Profil bearbeiten; Postfach für Nachrichten auch an Spieler, die offline sind (Blockieren, Melden, 90 Tage); kompaktes Menü bei niedrigen Fenstern; Community-Funktionen abschaltbar, Hinweis zum Datenschutz beim ersten Start; Bezeichnungen der Rangliste wie im Spiel |
| 0.28.1 | Lange Menüs (z. B. Sprachauswahl im Profil) lassen sich scrollen |
| 0.28.2 | Neue Adresse roelauncher.com; verständlicherer Hinweis bei Spielern ohne Profil; einmalige Bitte um einen Stern auf GitHub (nach 5 Spielstarts) und Knopf auf der Transparenzseite |
| 0.29.0 | Postfach mit Gesprächsverlauf (gesendete und empfangene Nachrichten je Spieler, gelesen-Haken, Gespräch löschen); Menüpunkt „Freunde & Chat“ mit Zähler (Anfragen, Flüstern, World-Chat); Blätterfunktion bei den News (6 pro Seite); Roadmap, Einstellungen und Transparenz als Symbole oben rechts; Zurück-Knopf im Profil; Knopf „Replays“ neben dem Spielen-Knopf; Transparenzseite aufgeräumt mit Herausgeber vo1dcreation; DirectX-12-Haken bleibt gespeichert; nach Spielstart über Steam bleibt der Launcher offen |
| 0.30.0 | Belohnungen: Abzeichen im Profil, exklusive Titelbilder und Avatare (z. B. für Turniersieger und Teilnehmer), gesperrte mit Hinweis in der Auswahl, Hinweis bei neuen Belohnungen; übersichtlichere Titelbild-Auswahl in Gruppen |
| 0.30.1 | Überarbeitete chinesische Texte (Beitrag aus der Community), Chat im Spiel nur noch für Konten, denen der Server ihn erlaubt (GMCHAT), Raum-Editor und Replays für alle Konten mit Webzugang, neuer Menüpunkt „Turniere“ (öffnet das Turniersystem des Servers), Lounge lädt erst beim ersten Öffnen und läuft im Hintergrund nicht weiter |
| 0.30.2 | ROE-OS-Protokoll 1.1: Umbenennungen im Spiel werden erkannt (Abfrage `NAME`), Profil, Avatar, Belohnungen, Postfach und Roadmap-Beiträge ziehen auf den neuen Namen um, Nachrichten und Profilaufrufe unter dem alten Namen werden weitergeleitet; Server-Webseite öffnet sich in der Sprache des Launchers |
| 0.30.3 | Rangliste, Live und Profil-Statistik laden wieder: Die öffentliche Schnittstelle von ROE-OS liegt jetzt direkt unter roe-os.de (vorher admin.roe-os.de), der Launcher nutzt die neue Adresse und weicht bei Bedarf auf die alte aus. Verbindungen zu Servern mit IPv6 und IPv4 (wie roe-os.de) probieren jetzt beide Wege parallel, statt bei hängendem IPv6 in die Zeitüberschreitung zu laufen. Neu: „Meine Tickets“ zeigt eigene Meldungen samt Antwort direkt im Launcher; Tickets hängen am Spielkonto (auch von anderen PCs), Ticketnummer und Code braucht man dafür nicht mehr |
| 0.31.0 | Turniere im Launcher: eigene Seite „Turniere“ mit allen angekündigten Turnieren des Servers (Start, Format, Region, Teams, Veranstalter, Check-in-Zeit, Anmelden, Turnierseite, Kalender); wer für nichts angemeldet ist, sieht auf der Spielen-Seite das nächste Turnier mit offener Anmeldung. Für angemeldete Turniere steht dort die eigene Karte mit Countdown, Team und Rolle. Ist der Check-in offen, checkt jedes Teammitglied das Team mit einem Klick ein, ohne Browser; Hinweis beim Öffnen des Check-ins und 10 Minuten vor Schluss, Turnierseite öffnet eingeloggt, Termin per Kalenderdatei. Freundesliste: „abwesend“ nach 10 Minuten ohne Eingabe (abschaltbar), „Online · Launcher offen“ statt „Offline“. Tickets lassen sich mit „Problem gelöst“ schließen, die Seitenleiste zeigt nur offene. Ein Knopf „Server-Webseite“ für alle Rollen, gleich benannt wie in Barrufets Launcher. Gesperrte Konten sehen, bis wann und warum. Die Chat-Datei im Spielordner wird ohne Chat-Freigabe des Servers vor dem Start entfernt, auch wenn sie von Hand angelegt wurde |
| 0.31.1 | Fehlerbehebungen: Konten- und Einstellungsdatei werden sicher gespeichert (kein Verlust der Kontoschlüssel bei Absturz), neue Konten gehen beim Namensabgleich nicht mehr verloren, Umbenennungen werden bis zur Bestätigung wiederholt. Einstellungen bleiben erhalten, wenn man sie während des Spiels ändert; Chat und Flüsterverläufe bleiben nach einem Spiel bestehen. Nach einem Kontowechsel zeigen Freunde, Turniere und Abwesend sofort das neue Konto. Start mit Windows ohne aufpoppende Dialoge, Alt+F4 lässt den Launcher im Infobereich weiterlaufen, sauberes Beenden. Spielen ist nicht mehr minutenlang gesperrt, wenn der Launcher vor dem Netzwerk startet, Avatare und Belohnungs-Avatare laden nach Fehlern erneut, Fenster passt auf kleine Bildschirme. Turnier- und Event-Leiste zum selben Turnier nicht doppelt, Menüpunkt Installation verschwindet bei bereits eingerichtetem Spiel, weitere Kleinigkeiten in Lounge und Einrichtung |
| 0.31.2 | Eigenes Profil lädt direkt nach dem Start zuverlässig: gleichzeitige Profil-Abfragen werden zusammengefasst, bei einem Fehler versucht der Launcher es nach 5 Sekunden erneut statt „Support-Seite nicht erreichbar“ stehen zu lassen; Fehlerantworten der Support-Seite stehen im Log. Große Durchsicht des ganzen Launchers: Ein offenes Flüstern bleibt nach einem Spiel oder Sprachwechsel offen (sprang auf den Weltchat zurück), ungelesene Nachrichten bleiben erhalten, zweimal Enter sendet nicht doppelt. Angenommene Solitär-Herausforderungen werden nicht mehr von der Tages-Mischung ersetzt, die Tages-Challenge wechselt nach Mitternacht richtig. Rangliste und Roadmap zeigen nach einem Filterwechsel immer die passende Auswahl, „Meine Tickets“ immer das aktuelle Konto, die Ticketnummer geht beim Senden nicht mehr verloren. Ist die Support-Seite überlastet, macht der Launcher eine gemeinsame Pause und Spielen bleibt sofort möglich. Firewall-Schritt lädt nur Module von Windows, gesperrte Sprachchat-Datei bricht den Start nicht mehr ab, beschädigte Einstellungen werden gesichert. Ungenutzter Code und ungenutzte Texte entfernt |
| 0.31.3 | Avatare in Profilen und im Postfach: Das richtige Bild (z. B. von Discord) erscheint sofort, sobald es geladen ist, bisher blieb das automatische Bild stehen, bis man das Profil erneut öffnete. Beim Öffnen eines Profils fragt der Launcher den Avatar neu ab, wenn die Angabe älter als 30 Sekunden ist. Die Turnierseite zeigt zuletzt beendete Turniere mit Sieger. |
| 0.31.4 | Matchmaking-Zeiten des Servers (in denen alle dieselbe Warteschlange spielen) erscheinen auf der Spielen-Seite, wenn sie laufen oder in den nächsten 24 Stunden beginnen, und auf der Matches-Seite mit Karten, Hinweisen und nächsten Terminen, immer in der Ortszeit des Spielers. |
| 0.32.0 | Großes Update für mehr Übersicht. Spielen-Seite: ein Hinweisbereich mit höchstens drei Zeilen statt vieler Balken, das Wichtigste zuerst. Hinweis-Karten kommen direkt von der Webseite, ohne Launcher-Update. Matches-Seite mit drei Reitern (Mitspielen, Laufende Matches, Custom-Spiele) und kompakten Zeilen; offene Räume und Suchende stehen nur noch einmal da. Matchmaking-Zeiten als kurze Terminliste, Hinweise unter „Details“; FPP und TPP im Wechsel mit nächstem Umschaltpunkt. Veränderte Spieldateien lassen sich vor dem Start mit einem Klick in Steam reparieren. Die Diagnose prüft zusätzlich Spieldateien und Windows-Firewall. Meldung, wenn das Spiel läuft, aber nicht mit dem Server verbunden ist. Markierung der Region, in der die meisten suchen. |
| 0.32.1 | Nach dem Umbenennen im Spiel bleibt der Avatar sofort erhalten; bisher war bis zu 10 Minuten ein automatisches Bild zu sehen, wenn man das eigene Profil nicht öffnete. Arabische und russische Texte von Muttersprachlern überarbeitet. Beim Flüstern steht der Empfänger auf Arabisch jetzt überall dabei. Ein neues Konto ist jetzt sofort nach dem ersten Spielstart ausgewählt: „Server Website“, „Replays“, Freunde und Postfach fehlten bisher, bis man das Spiel beendete. Tickets: Man kann jetzt direkt im Launcher auf eine Antwort des Supports antworten und sieht den ganzen Verlauf. Eine Meldung landet auch bei schlechter Verbindung nur einmal beim Support. |
| 0.33.0 | Neues Aussehen passend zur Webseite, mit eigener Schrift und bewegtem Hintergrund (abschaltbar, pausiert beim Spielen). Größere Texte und einheitliche Knöpfe; auf kleinen Bildschirmen wird die ganze Oberfläche verkleinert. „In Steam reparieren“ steht dauerhaft in den Einstellungen. Einheitliches Datumsformat. Freunde, die nur den Launcher offen haben, gelten jetzt als online. |
| 0.33.1 | Der bewegte Hintergrund wird beim Spielen jetzt ganz angehalten. In 0.33.0 war er nur pausiert und beschäftigte den PC trotzdem weiter, was im Spiel zu Mikrorucklern führen konnte. „Alle Regionen“ im Serverstatus ist jetzt immer die Summe der Regionen darunter. |
| 0.34.0 | Start über Steam ohne Neustart: Der Launcher bleibt offen, Steam zählt die Spielzeit trotzdem. Rückfrage, bevor ein weiteres Konto angelegt wird. Stärke der Bots bei laufenden Matches. Weicherer Übergang am Gebirge im Hintergrund. |
| 0.17 | Signierte Updates (Schlüssel nur beim Herausgeber), verständliche Meldung bei Zeitüberschreitung, keine Firewall-Abfrage bei ausgeschalteter Funktion, Aufräumen alter .NET-Versionen und nur eigener `*.old`-Dateien, `host` und `host:8001` gelten als derselbe Server |
| 0.16 | Twitch-Livestreams: Top 4 auf der Spielen-Seite, eigene Seite „Streams“ |
| 0.15 | Font-Awesome-Symbole, Steam-Knopf in der Form von SPIELEN, ruhigerer Hover, Seitenleiste ohne Rundungen, Kacheln sauber gerundet |
| 0.14 | Ping zum Server, Symbole in Navigation und Knöpfen, abgerundete Ecken (5 px) |
| 0.12 | „Problem melden“ direkt aus dem Launcher, Knopf in der Seitenleiste |
| 0.11 | Kompakte Spielen-Seite ohne Scrollen, Arabisch, Knopf „Über Steam“, begrenzte Protokolle, keine Abfragen bei minimiertem Fenster |
| 0.10 | Event-Countdown, Start über Steams Spielen-Knopf, TLS-Servername `roe-os.de` (wie Barrufets Skript), Firewall-Abfrage im Vordergrund, Name „RoE Community Launcher“, Lizenz GPL-3.0 |
| 0.9 | Aufgeräumter Programmordner (.NET in `runtime\`), Starttest in der Pipeline, Englisch beim ersten Start, Sprachwahl im Assistenten |
| 0.8 | Update per Klick, Modi und Warteschlangen im Serverstatus, News als Kacheln mit Artikelansicht |
| 0.7 | Neuigkeiten mit Titelbildern |
| 0.6 | Neuigkeiten, Discord, eigene Dialoge, Sicherheitsverbesserungen |
| 0.5 | Mehrsprachigkeit, neuer Serverstatus, Update-Hinweis, Sicherheits- und Optikkorrekturen |

## Mitmachen und übersetzen

Der Launcher spricht Englisch, Deutsch, Chinesisch, Russisch und Arabisch. Gesucht werden Muttersprachler, die die Texte prüfen oder eine neue Sprache beisteuern, ganz ohne Programmierkenntnisse:

- Neue Sprache (Spanisch, Portugiesisch, Polnisch, Türkisch, …): [#4](https://github.com/vo1dcreation/roe-community-launcher/issues/4)
- Idee für ein drittes Lounge-Spiel: [#5](https://github.com/vo1dcreation/roe-community-launcher/issues/5)

So geht’s im Browser: im Issue kurz Bescheid geben, [`tools/i18n/texts.json`](tools/i18n/texts.json) öffnen, auf den Stift klicken, die Einträge der eigenen Sprache anpassen (Platzhalter wie `{0}` bleiben) und mit *Propose changes* einen Pull Request erstellen. Wer eine Übersetzung beiträgt, steht im englischen README unter Credits.

## Für Entwickler
- **Bauen:** Visual Studio 2022/2026 mit „.NET-Desktopentwicklung“ (.NET SDK 11), `ROECommunityLauncher.sln`, F5.
- **Paket lokal:** `build.cmd` (wie die Pipeline, Ergebnis in `publish\ROECommunityLauncher`).
- **Release:** über die Pipeline, siehe [`RELEASE.md`](RELEASE.md) – zuerst als Pre-release, nach grünem Durchlauf und Test freigeben.
- **Texte:** `ROECommunityLauncher\Services\Strings.cs` (je Sprache ein Wörterbuch mit gleichen Schlüsseln).

Konfiguration in `ROECommunityLauncher\Config\launcher.json`:

| Feld | Bedeutung |
|---|---|
| `newsUrl` | HTTPS-Adresse von `news/news.json`, z. B. über raw.githubusercontent.com. Leer = nur `Config\news.json`. |
| `discordUrl` | Discord-Einladung (nur `https://discord.gg/…`). |
| `updateRepo` | GitHub-Repository für Updates, z. B. `vo1dcreation/roe-community-launcher`. Leer = keine Prüfung. |
| `sourceUrl` | Link zum öffentlichen Quellcode (Transparenz-Seite). |
| `downloadEnabled`, `manifestUrl`, `manifestPublicKey` | Spiel-Download über signiertes Manifest. Standard: aus (erst nach Freigabe durch den Rechteinhaber). |
| `steamAppId` | 755790 |

## Deinstallieren
Der Launcher wird nicht installiert, er läuft aus seinem Ordner. So entfernst du alles:
1. In den Einstellungen „Mit Windows starten“ ausschalten und unter Firewall „Alle Regeln entfernen“ klicken.
2. Den Launcher beenden (Infobereich → Beenden).
3. Den Launcher-Ordner löschen und den Ordner `%APPDATA%\ROECommunityStarter` (Einstellungen, Protokolle, Solitär).
Der Spielordner bleibt unverändert: Die Sprachchat-Datei tauscht der Launcher nur während des Spiels und stellt das Original danach wieder her.

## Code signing policy
Releases are not code-signed yet; a code signing certificate for open source developers is being arranged. Until then every release is verifiable: build provenance attestation and `SHA256SUMS.txt`, see [TRANSPARENCY.md](TRANSPARENCY.md).

**Team roles**
- Committers and reviewers: [vo1dhaX](https://github.com/vo1dcreation) (maintainer). Contributions from others (pull requests) are reviewed by the maintainer before they are merged.
- Approvers: [vo1dhaX](https://github.com/vo1dcreation). Every release is approved by hand before it is signed.
- Development is assisted by an AI coding assistant (Claude by Anthropic), working on behalf of the maintainer; all changes go through this repository and its public history.

**What gets signed:** only `ROECommunityLauncher.exe` and `ROECommunityLauncher.dll`, built by GitHub Actions from this repository ([release workflow](.github/workflows/release.yml)). Bundled third-party files (the .NET runtime by Microsoft, already signed by Microsoft; `tools/voice/GCloudVoice.dll` from the open-source project [roe-os-client](https://github.com/mschnati/roe-os-client)) are not signed by us.

**Privacy policy:** This program connects to the game server you choose, checks GitHub for updates (can be turned off), and, for the community features (avatars, roadmap, online Solitaire, player profiles, mailbox, streams), to our support site. The community features can be turned off in the settings; a notice is shown on first start. Everything the launcher sends and stores is listed in [TRANSPARENCY.md](TRANSPARENCY.md); privacy policy of the support site: https://roelauncher.com/privacy.php

## Lizenz
GNU General Public License v3.0 (siehe [`LICENSE`](LICENSE)), wie das Projekt von Barrufet ([mschnati/roe-os-client](https://github.com/mschnati/roe-os-client)), dessen Join-Logik der Launcher nach C# portiert und dessen Sprachchat-DLL er mitliefert.
Ring of Elysium und zugehörige Marken gehören ihren jeweiligen Rechteinhabern; dies ist ein nicht-kommerzielles Community-Projekt ohne Verbindung zu ihnen.

## Avatare

Die Avatar-Bilder in `ROECommunityLauncher/Assets/Avatars/` sind © vo1dhaX und nur zur Verwendung im RoE Community Launcher bestimmt. Sie sind von der GPL-3.0 des Quellcodes ausgenommen; Weitergabe oder Verwendung außerhalb des Launchers nur mit Erlaubnis.

## Logo, Symbol und Hintergrund

Das RoE-OS-Design (`Assets/logo.png`, `Assets/splash-logo.png`, `Assets/app.ico`, `Assets/wallpaper.jpg`, der animierte Hintergrund in `Assets/Scene/`, die Spielgrafiken in `Assets/lounge/`) ist © vo1dhaX und ebenfalls von der GPL-3.0 ausgenommen. Details zu Schriften und Marken stehen in [THIRD_PARTY.md](THIRD_PARTY.md).
