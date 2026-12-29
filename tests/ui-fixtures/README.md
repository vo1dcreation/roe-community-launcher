# Beispieldaten für den UI-Testmodus

Mit diesen Dateien startet der Launcher **ohne Server und ohne Netz**, damit eine CI-Aufgabe jede Seite mit realistischem Inhalt
ansehen und fotografieren kann. Alle Namen, Texte, Zahlen und Bilder sind erfunden (Bilder mit Python/PIL erzeugt).

## Start

```
ROECommunityLauncher.exe --ui-test <de|en|zh|ru|ar> --ui-out <Ausgabeordner> --ui-fixtures tests\ui-fixtures
```

Im Testmodus gilt:

- Einstellungen, Konto und Spielordner liegen unter `<Ausgabeordner>\appdata` (nicht in `%AppData%`). Der Testspieler heißt
  **Testpilot**, Server ist `roe-os.de`, die Einrichtung gilt als erledigt, die Sprache ist die angegebene.
- Es werden keine Sockets geöffnet: HTTP kommt aus `http/`, der Account-Dienst aus `account/`.
- Kein Einzelinstanz-Mutex, kein Ladebildschirm, keine Einrichtung, keine Update-Prüfung, kein Autostart, kein Infobereichssymbol,
  kein Discord, kein Spielstart (SPIELEN tut nichts), keine Netzwerk-Diagnose, kein Selbst-Neustart. Links, die über den gemeinsamen Öffnen-Weg
  (`MainWindow.OpenUrl`) laufen, werden nur protokolliert; einzelne Knöpfe starten den Browser weiterhin selbst (Turnierseite/Kalender öffnen,
  Ticket-Status, Datenschutzseite im Meldefenster, Avatar-Anmeldung bei Discord) und sollten beim Durchklicken ausgelassen werden.
- `<Ausgabeordner>\ui-test.log` zeigt jede Anfrage: `HTTP HIT <url> -> <datei>`, `HTTP MISS <url>`, `ACCOUNT HIT <BEFEHL> -> …`,
  `ACCOUNT MISS <BEFEHL>` sowie gesperrte Aktionen. Ein MISS ist kein Fehler, die Seite zeigt dann ihren „keine Daten“-Zustand.

## Testlauf (UiTestRunner)

Im Testmodus geht `Services/UiTestRunner.cs` selbst alle Seiten durch, macht Screenshots und prüft den Inhalt. Beendet wird der Launcher danach von selbst.

- **Größen:** 1440x900 und 1440x860 (unter 880 px Höhe schaltet das Menü auf „kompakt“). Windows begrenzt das Fenster auf den Bildschirm; im Testmodus wird dieses Limit
  per `WM_GETMINMAXINFO` angehoben. Stimmt die Größe trotzdem nicht, gibt es einen `error` und der Lauf geht weiter.
  Dazu einmal die Spielen-Seite bei 1100x704 als `play-small` (Datei im Ordner `1440x900`).
- **Seiten je Größe:** play, news, streams, live, leaderboard, tournaments, roadmap, lounge, friends, settings-general / -game / -social / -updates / -help, trans,
  profile (Testpilot), profile-rival (Rival_Fox), mail, friends-panel (Freundesleiste über der Startseite, Liste), friends-panel-chat und mytickets („Meine Tickets“ mit Verlauf).
- **Eigene Fenster** (einmal, Dateien im Ordner `1440x900`): report-window („Problem melden“), setup-1 bis setup-4 (Einrichtung), dialog (Beispieldialog),
  toast (Hinweis unten rechts) und tray (Menü im Infobereich). Sie werden nur mit `Show()` geöffnet und danach geschlossen.
- **Warten:** mindestens 1,5 s, danach bis zu 6 s, bis keine Ladeanzeige („Wird geladen …“, Fortschrittsbalken) mehr sichtbar ist.
- **Automatische Prüfungen:** `error` bei Textschlüsseln statt Text und bei Fehlern, die die globalen Handler der App melden, sowie bei leerem Screenshot und falscher Fenstergröße;
  `warning` bei abgeschnittenen oder überlaufenden Texten, unterdrückten Dialogen (`Dlg.Show` und Eingabefenster blockieren im Testmodus nie, sie liefern Abbrechen/Standard)
  und `HTTP MISS` / `ACCOUNT MISS` (außer Update-Prüfung und schreibende Aktionen).
- **Zeitlimit:** 4 Minuten für den ganzen Lauf, danach wird die `manifest.json` mit einem `error` geschrieben.

Ausgabe (`<out>` = Wert von `--ui-out`, im Workflow `ui-results/<sprache>`):

```
<out>/manifest.json
<out>/ui-test.log
<out>/<sprache>/<B>x<H>/<seite>.png      z. B. ui-results/de/de/1440x900/leaderboard.png
```

`manifest.json`: `{ "lang", "screens": [ { "page", "size", "file", "description" } ], "checks": [ { "page", "size", "severity", "message" } ] }`.
`file` ist relativ zu `<out>` (z. B. `de/1440x900/leaderboard.png`), `description` ist der kurze deutsche Seitenname.
Exitcode 0 = durchgelaufen (auch mit Befunden), 1 = Ausnahme im Lauf (steht als `error` im Manifest), 3 = Zeitüberschreitung, 2 = ungültige Argumente.

## Regel Adresse → Datei (HTTP, `http/`)

`https://<host>/<pfad>?<query>` wird zu `http/<host>/<pfad>` (ohne Schema, Port, Fragment). Ohne Pfad heißt die Datei `index`.

**Query:** Schlüssel und Werte werden entschlüsselt, alles außer Buchstaben, Ziffern, `.` `_` `-` wird zu `_`; Paare als `schluessel=wert`,
mit `&` verbunden. Die Query wird mit `__` an den Dateinamen gehängt, bei bekannter Endung (`.json .png .jpg .jpeg .txt`) davor.
Beispiel: `…/api/public/v1/leaderboard?sort=rating` → `…/leaderboard__sort=rating.json`.

**Suche, erster Treffer gewinnt, sonst 404:**

1. mit Query: die ganze Query, dann die Query ohne das jeweils letzte Paar, dann jedes einzelne Paar (in der Reihenfolge der Adresse);
2. ohne Query.

Jede Variante probiert den Namen selbst, dann `Name.json`, dann `Name.txt`. So passt `api/streams.php` zu `streams.php.json`
und `api/public/v1` zu `v1.json` (neben dem Ordner `v1/`). Der Content-Type richtet sich nach der Endung der gefundenen Datei
(json, png, jpg/jpeg, txt).

**POST mit JSON-Körper** (alle Seiten unter `roelauncher.com/api/*.php`): Als Query gelten `action` und, falls im Körper vorhanden,
`player`, `id`, `view` (in dieser Reihenfolge). Konto-Angaben (`server`, `name`, `owner`) zählen nicht.
Beispiel: `{"action":"get","player":"Rival_Fox",…}` → `profile.php__action=get&player=Rival_Fox.json`.

## Regel Account-Dienst (`account/`)

Befehl = erstes Wort der gesendeten Zeile, in Großbuchstaben: `FRIENDS <token>` → `account/FRIENDS.txt`. Die **erste Zeile** der Datei ist
die Antwort (eine Zeile, so wie der Server sie schickt, z. B. `OK players=43 …`; JSON-Antworten stehen in einer Zeile).
Fehlt die Datei, ist die Antwort `null` wie bei einem Server, der nicht antwortet (Launcher zeigt „offline“). Parameter wie Token oder Cursor
spielen keine Rolle.

## Welche Datei speist welche Seite

| Seite / Bereich | Datei(en) |
|---|---|
| Spielen: Serverstatus, Regionen, Warteschlangen, Ping | `account/INFO.txt`, `account/STATS.txt`, `account/VERSION.txt` (Ping ist fest 23 ms) |
| Spielen: Konto-Rolle („Server-Website“-Knopf) | `account/ROLE.txt` |
| Spielen: Name/Umbenennung | `account/NAME.txt` |
| Spielen: Live-Zeile, Seite **Matches** | `http/roe-os.de/api/public/v1/matches.json` |
| Spielen: Turnier-Leiste, Seite **Turniere** | `http/roe-os.de/api/public/v1/tournaments__scope=listed.json`, `…/tournaments.json` (beendete), `http/roe-os.de/api/launcher/v1/checkins.json` |
| **Neuigkeiten** (3 Einträge, davon ein Event mit Countdown) | `http/raw.githubusercontent.com/vo1dcreation/roe-community-launcher/main/news/news.json` und `…/news/images/*.png` |
| **Streams** (5 Streams, lange/chinesische/russische Titel) | `http/roelauncher.com/api/streams.php.json`, `http/roelauncher.com/cache/twitch/*.jpg` |
| **Rangliste** (Auswahl, 15 Spieler, lange, arabische und chinesische Namen) | `http/roe-os.de/api/public/v1.json`, `…/v1/leaderboard__sort=rating.json`, `…__sort=kills.json`, `…__sort=survival.json` |
| Rangliste: „meine Platzierung“, Suche, Profil-Platzierungen | `http/roe-os.de/api/public/v1/leaderboard/player__name=<Name>.json` (für alle 15 Spieler) |
| **Freunde** (online, im Match, im Raum, suchend, offline, Anfragen ein/aus) | `account/FRIENDS.txt` |
| **Chat** (World, Flüstern mit Eisfuchs, Graupelhexe und einem arabischen Spieler) | `account/CHAT.txt`, `account/VERSION.txt` (friends=1 chat=1) |
| Avatare der Spieler | `http/roelauncher.com/api/avatar.php__action=get.json` |
| **Profil** von Testpilot (eigenes Profil, Bearbeiten) | `…/api/profile.php__action=me.json`, `…__action=get&player=Testpilot.json` |
| **Profil** eines anderen Spielers (Rival_Fox, Titelbild und Avatar als Belohnung) | `…/api/profile.php__action=get&player=Rival_Fox.json` |
| **Postfach** (3 ungelesen, 1 gesendet, 1 blockiert) | `…/api/profile.php__action=inbox.json`, `…__action=unread.json`, `…__action=blocks.json` |
| **Belohnungen** (Abzeichen, Titelbilder, Avatar) | `http/roelauncher.com/api/rewards.php.json`, `http/roelauncher.com/assets/rewards/*.png` |
| **Roadmap** (Ideen, Plan, Erledigt, jeder Eintrag mit Kommentaren) | `…/api/roadmap.php__action=list&view=<ideas\|roadmap\|done>.json`, `…__action=get&id=<1-10>.json` |
| **Meine Tickets** („Problem melden“) und FAQ | `…/api/my-tickets.php.json`, `…/api/faq.php.json` |
| Spielen: Karten (Wartung, Event mit Link) | `http/roelauncher.com/api/cards.php.json` |
| Lounge: Solitär online | `…/api/solitaire.php__action=day.json`, `…__action=board.json`, `…__action=who.json` |

## Nicht nachgebildet

- **Spielstart, Firewall, Sprachchat-DLL, Steam, Discord, Autostart, Update-Installation:** laufen im Testmodus nicht (siehe oben).
  Die Seiten dazu (Einstellungen, Transparenz) werden angezeigt, ihre Systemabfragen liefern „nichts gefunden“.
- **Schreibende Aktionen** (Freund hinzufügen, Nachricht senden, Abstimmen, Profil speichern, Ticket senden, Einchecken, Avatar ändern):
  Dafür gibt es absichtlich keine Dateien, der Launcher zeigt die Meldung für „Server nicht erreichbar“.
- **Netzwerk-Diagnose** (Seite Transparenz): gibt nur eine Zeile aus, dass sie im Testmodus übersprungen wird.
- **Zeitabhängiges:** Das Event in den News beginnt 2030, die Turniere 2035 (die Texte „in n Tagen“ ändern sich also von selbst).
  Alles andere hat feste Zeitstempel (18.12.2026).
- Die Platzierungen in den Profilen sind für alle Regionen/Teams/Ansichten gleich (eine Datei je Spieler).

## Neue Daten ergänzen

Zuerst im Log nach `HTTP MISS` oder `ACCOUNT MISS` suchen, dann die Datei nach den Regeln oben anlegen. Formate stehen im Code:
`LeaderboardService`, `TournamentService`, `StreamService`, `RoadmapService`, `ProfileService`, `RewardService`, `ReportService`,
`NewsService` (Services) und `AccountClient`, `SocialClient` (Roe).
