# Texte (5 Sprachen)

Alle Texte des Launchers stehen in `texts.json`: je Schlüssel Deutsch, Englisch, Chinesisch, Russisch und Arabisch.
`Services/Strings.cs` wird daraus erzeugt und nicht von Hand bearbeitet.

```
python tools/i18n/gen.py           # Strings.cs neu schreiben
python tools/i18n/gen.py --check   # nur prüfen
```

Der Workflow „Texte prüfen“ meldet einen Fehler, wenn eine Sprache fehlt, Platzhalter wie `{0}` nicht in allen
Sprachen gleich sind oder `Strings.cs` nicht zu `texts.json` passt.
