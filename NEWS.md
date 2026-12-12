# Neuigkeiten pflegen

Der Launcher zeigt Neuigkeiten als Blog auf der Seite **Neuigkeiten**: Titelbild, Kategorie, Datum, Titel, Text und optional ein Link.
Ungelesene Einträge zählt ein Hinweis in der Seitenleiste; der neueste erscheint mit kleinem Vorschaubild auch auf der Spielen-Seite.
Neuigkeiten brauchen kein neues Launcher-Release: Änderungen an `news/` sind nach wenigen Minuten bei allen Spielern sichtbar.

## Eine Neuigkeit mit Titelbild veröffentlichen (im Browser, ohne Programme)

**1. Bild hochladen**
1. Im Repository den Ordner `news/images` öffnen.
2. **Add file → Upload files** → Bild hineinziehen → **Commit changes**.
   - Format **1280 × 720 Pixel (16:9)**, JPG mit Qualität ~85, möglichst unter 500 KB (erlaubt: JPG/PNG bis 2 MB).
   - Der Launcher schneidet das Bild passend zu: Die Kachel zeigt die Mitte (ca. 1280 × 540), die Artikelansicht ca. 1280 × 506, das kleine Vorschaubild auf der Spielen-Seite kürzt links und rechts.
   - **Sicherer Bereich:** Text und Logos nur innerhalb von 1160 × 460 Pixeln in der Bildmitte (oben und unten je 130 px, links und rechts je 60 px Rand). Vorlage mit Hilfslinien: [`news/vorlage-titelbild-1280x720.png`](news/vorlage-titelbild-1280x720.png).
   - Überschriften mindestens 60 px hoch – in der Kachel erscheinen sie etwa viermal kleiner. Lieber wenig Text, die Details stehen im Beitrag.
   - Dateiname ohne Leer- und Sonderzeichen, z. B. `2026-12-01-wartung.jpg`. Für ein neues Bild immer einen neuen Namen wählen (der Launcher hält Bilder 24 Stunden im Zwischenspeicher).

**2. Eintrag schreiben**
1. `news/news.json` öffnen → Stift-Symbol (Bearbeiten).
2. Direkt nach `"items": [` den neuen Eintrag einfügen (Vorlage unten) und hinter seine schließende `}` ein Komma setzen.
3. **Commit changes**.

**3. Prüfung abwarten**
Unter **Actions** läuft „News prüfen“. Grüner Haken = alles in Ordnung. Ein rotes ✕ nennt den Fehler (z. B. fehlendes Komma, falscher Bildname); dann Datei korrigieren und erneut speichern.

Nach wenigen Minuten sehen alle Spieler die Neuigkeit.

## Vorlage
```json
{
  "id": "2026-12-01-wartung",
  "type": "maintenance",
  "date": "2026-12-01",
  "until": "2026-12-02",
  "pinned": true,
  "image": "images/2026-12-01-wartung.jpg",
  "title": {
    "de": "Serverwartung am 1. Dezember",
    "en": "Server maintenance on December 1",
    "zh": "12月1日服务器维护",
    "ru": "Техническое обслуживание 1 декабря"
  },
  "text": {
    "de": "Der Server ist von 18:00 bis 20:00 Uhr nicht erreichbar.\n\nDanach stehen neue Matchmaking-Einstellungen bereit.",
    "en": "The server is unavailable from 6:00 pm to 8:00 pm CET.\n\nNew matchmaking settings are available afterwards."
  },
  "link": "https://discord.gg/ringofelysium"
},
```

| Feld | Pflicht | Bedeutung |
|---|---|---|
| `id` | ja | Eindeutig; nur Buchstaben, Ziffern, `.` `_` `-`. Nie ändern, sonst gilt der Eintrag als neu. |
| `type` | ja | `event` (orange), `patch` = Update (grün), `maintenance` = Wartung (rot), `info` (blau). |
| `date` | ja | `JJJJ-MM-TT`. Ein Datum in der Zukunft veröffentlicht den Eintrag automatisch an diesem Tag. |
| `until` | nein | `JJJJ-MM-TT`. Danach wird der Eintrag automatisch ausgeblendet. |
| `pinned` | nein | `true` = immer oben. |
| `image` | nein | Titelbild aus `news/images`, angegeben als `images/name.jpg`. Nur JPG/PNG, max. 2 MB. |
| `title` | ja | Je Sprache `de`, `en`, `zh`, `ru`, `ar` (Arabisch, wird von rechts nach links angezeigt); mindestens Englisch (Fallback). Max. 120 Zeichen. |
| `text` | nein | Wie `title`, max. 4000 Zeichen. `\n` = neue Zeile, `\n\n` = neuer Absatz. |
| `link` | nein | Nur `https://`. Erscheint als Knopf „Mehr erfahren“. |
| `start` | nein | Beginn eines Events, `JJJJ-MM-TT HH:MM` in deutscher Zeit (z. B. `2026-12-05 20:00`; Sommer-/Winterzeit automatisch). Der Launcher zeigt dann auf der Spielen-Seite einen Countdown – jedem Spieler in seiner eigenen Ortszeit. |
| `end` | nein | Ende des Events im selben Format. Ohne Angabe: 3 Stunden nach `start`. Bis dahin steht dort „Läuft jetzt“, danach verschwindet die Leiste. |

## Playtest ankündigen (mit Countdown)
Vorlage für das Wochenende. `date` ist der Tag, ab dem die Ankündigung erscheint; `until` blendet sie nach dem Playtest aus.
```json
{
  "id": "playtest-2026-12-05",
  "type": "event",
  "date": "2026-11-30",
  "until": "2026-12-06",
  "start": "2026-12-05 20:00",
  "end": "2026-12-05 23:00",
  "image": "images/events.jpg",
  "title": {
    "de": "Community-Playtest am Samstag",
    "en": "Community playtest on Saturday",
    "zh": "周六社区测试",
    "ru": "Тест сообщества в субботу",
    "ar": "اختبار المجتمع يوم السبت"
  },
  "text": {
    "de": "Am Samstag ab 20:00 Uhr spielen wir gemeinsam. Treffpunkt ist der Discord.",
    "en": "Join us on Saturday from 8:00 pm (CET). We meet on Discord."
  },
  "link": "https://discord.gg/ringofelysium"
},
```
Liegen mehrere Events in der Zukunft, zeigt der Launcher immer das nächste.

## Fertige Titelbilder
- `images/launcher-updates-v2.jpg` – für Updates (`patch`)
- `images/events.jpg` – für Playtests und Events (`event`)
- `images/info.jpg` – für Infos (`info`)
- `images/maintenance.jpg` – für Wartungen (`maintenance`)

## Tipps für einen guten Blog
- **Titel kurz halten**, die Details gehören in den Text.
- **Ein Bild pro Eintrag** wirkt am stärksten; Screenshots aus dem Spiel oder Event-Grafiken eignen sich gut.
- **Wartungen** mit `until` versehen, dann verschwinden sie danach von selbst.
- **Wichtiges anheften** (`pinned`), aber nur ein, zwei Einträge gleichzeitig.
- Fehlt eine Sprache, zeigt der Launcher Englisch, dann Deutsch.

## Sicherheit und Grenzen
- Angezeigt werden nur Text und Bilder aus `news/images` (derselbe Ordner wie der Feed). Fremde Bildadressen, HTML oder Skripte werden ignoriert.
- Höchstens 50 Einträge und 20 Bilder werden geladen. Ist GitHub nicht erreichbar, zeigt der Launcher den zuletzt geladenen Stand.
- Titelbilder erscheinen ab Launcher-Version 0.7. Ältere Versionen zeigen dieselben Einträge ohne Bild.
