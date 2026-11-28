# Neuigkeiten pflegen

Der Launcher zeigt Neuigkeiten auf der Seite **Neuigkeiten**. Ungelesene Einträge zählt ein Hinweis in der Seitenleiste,
der neueste erscheint zusätzlich als Leiste auf der Spielen-Seite. Laufende Wartungen werden dort immer angezeigt.

## Einmalig einrichten
1. Die Datei `news/news.json` liegt im GitHub-Repository des Launchers.
2. In `ROECommunityLauncher\Config\launcher.json` die Adresse eintragen (Beispiel):
   `"newsUrl": "https://raw.githubusercontent.com/vo1dcreation/roe-community-launcher/main/news/news.json"`
3. Mit dem nächsten Release ausliefern. Ab dann lädt jeder Launcher die Datei beim Start und alle 15 Minuten.

Ohne `newsUrl` zeigt der Launcher nur die mitgelieferte `Config\news.json`.

## Eine Neuigkeit veröffentlichen
1. Auf GitHub `news/news.json` öffnen → Stift-Symbol (Bearbeiten).
2. Einen Eintrag oben in `items` einfügen (Vorlage unten), auf Kommas zwischen den Einträgen achten.
3. „Commit changes“. Die Prüfung „News prüfen“ läuft automatisch; ein roter Haken nennt den Fehler.
4. Nach wenigen Minuten sehen alle Spieler die Neuigkeit (GitHub hält die Datei bis zu ca. 5 Minuten im Zwischenspeicher).

Kein neues Launcher-Release nötig.

## Vorlage
```json
{
  "id": "2026-12-01-wartung",
  "type": "maintenance",
  "date": "2026-12-01",
  "until": "2026-12-02",
  "pinned": true,
  "title": {
    "de": "Serverwartung am 1. Dezember",
    "en": "Server maintenance on December 1",
    "zh": "12月1日服务器维护",
    "ru": "Техническое обслуживание 1 декабря"
  },
  "text": {
    "de": "Der Server ist von 18:00 bis 20:00 Uhr nicht erreichbar.",
    "en": "The server is unavailable from 6:00 pm to 8:00 pm (CET)."
  },
  "link": "https://discord.gg/4rwvTUkXY"
}
```

| Feld | Pflicht | Bedeutung |
|---|---|---|
| `id` | ja | Eindeutig, nur Buchstaben, Ziffern, `.` `_` `-`. Nie ändern, sonst gilt der Eintrag als neu. |
| `type` | ja | `event`, `patch` (Update), `maintenance` (Wartung) oder `info`. Bestimmt Farbe und Bezeichnung. |
| `date` | ja | `JJJJ-MM-TT`. Ein Datum in der Zukunft veröffentlicht den Eintrag erst an diesem Tag. |
| `until` | nein | `JJJJ-MM-TT`. Danach wird der Eintrag ausgeblendet. |
| `pinned` | nein | `true` = immer oben. |
| `title` | ja | Je Sprache `de`, `en`, `zh`, `ru`. Mindestens Englisch, das ist der Fallback. Max. 120 Zeichen. |
| `text` | nein | Wie `title`, max. 4000 Zeichen. Zeilenumbruch mit `\n`. |
| `link` | nein | Nur `https://`. Erscheint als Knopf „Mehr erfahren“. |

## Gut zu wissen
- Angezeigt wird nur Text. Bilder, HTML oder Skripte werden nicht unterstützt; das hält den Feed sicher und transparent.
- Fehlt eine Sprache, zeigt der Launcher Englisch, dann Deutsch.
- Höchstens 50 Einträge werden angezeigt. Alte Einträge mit `until` laufen automatisch aus, ohne Löschen.
- Ist GitHub nicht erreichbar, zeigt der Launcher den zuletzt geladenen Stand.
