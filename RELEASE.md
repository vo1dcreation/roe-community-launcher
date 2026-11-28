# Release und Updates

## Empfehlung: GitHub statt eigenem Webserver
Für den Launcher selbst reicht GitHub, ein eigener Webserver ist nicht nötig:
- **Pipeline:** GitHub Actions baut die Dateien aus einem bestimmten Commit. Niemand baut auf dem eigenen PC, das Build-Protokoll ist öffentlich.
- **Nachweis:** Prüfsummen (`SHA256SUMS.txt`) und eine Build-Bescheinigung belegen, dass die Dateien aus genau diesem Quellcode stammen.
- **Updates:** Der Launcher fragt beim Start die neueste Version unter GitHub Releases ab und zeigt einen Hinweis mit Link. Er lädt nichts selbst herunter und führt nichts aus.
- **Kosten:** Für öffentliche Repositories kostenlos.

Ein eigener Webserver wird erst für die Spieldateien gebraucht (Download-Modul), und auch das erst nach Freigabe durch den Rechteinhaber.

## Einmalig einrichten
1. Öffentliches GitHub-Repository anlegen, z. B. `vo1dcreation/roe-community-launcher`, und den Projektordner hochladen.
2. In `ROECommunityLauncher\Config\launcher.json` eintragen:
   - `"updateRepo": "vo1dcreation/roe-community-launcher"`
   - `"sourceUrl": "https://github.com/vo1dcreation/roe-community-launcher"`
   - `"newsUrl": "https://raw.githubusercontent.com/vo1dcreation/roe-community-launcher/main/news/news.json"`
3. Unter Settings → Actions → General „Workflow permissions: Read and write“ erlauben.

## Ein Release veröffentlichen
1. Version in `ROECommunityLauncher\ROECommunityLauncher.csproj` (`<Version>`) erhöhen und committen (beim ersten Release: 0.6.0, bereits gesetzt).
2. Auf GitHub im Repository: **Releases → Draft a new release**.
3. **Choose a tag** → neuen Tag eintippen, z. B. `v0.6.0` → „Create new tag on publish“.
4. Titel z. B. `ROE Community Launcher 0.6.0`, optional „Generate release notes“, dann **Publish release**.
5. Die Pipeline (`.github/workflows/release.yml`) startet automatisch (Reiter **Actions**), baut den Launcher und hängt nach einigen Minuten
   `ROECommunityLauncher-0.6.0-win-x64.zip` und `SHA256SUMS.txt` an das Release.
6. Spieler mit älterer Version sehen beim nächsten Start den Hinweis „Version x ist verfügbar“.

Der Tag muss zur Version in der `.csproj` passen (`v0.6.0` ↔ `0.6.0`); die Pipeline setzt die Version aus dem Tag.

## So funktioniert das Update aus Spielersicht
1. Ihr veröffentlicht ein neues Release (z. B. `v0.7.0`). Die Pipeline baut es und hängt die Dateien an das Release.
2. Beim nächsten Start fragt jeder Launcher (sofern „Beim Start nach Updates suchen“ aktiv ist) bei GitHub die neueste Version ab.
   Das ist eine einzelne, kleine Anfrage an api.github.com; sie erscheint im Live-Protokoll der Transparenz-Seite.
3. Ist die Version neuer als die installierte, erscheint oben auf der Spielen-Seite „Version 0.7.0 ist verfügbar“ mit dem Knopf **Herunterladen**.
   Der Knopf öffnet die Release-Seite im Browser; Entwürfe und Vorab-Versionen (Pre-Release) werden nicht angeboten.
4. Der Spieler lädt das ZIP, schließt den Launcher und ersetzt den Programmordner. Konten, Einstellungen und Neuigkeiten-Stand liegen in `%APPDATA%` und bleiben erhalten.
5. Manuell prüfen geht jederzeit unter Einstellungen → Updates → **Jetzt prüfen**.

Der Launcher lädt und startet bewusst nichts selbst: Jede neue Version kommt nachvollziehbar aus der Pipeline, mit Prüfsummen und Build-Bescheinigung.

Unabhängig davon können Neuigkeiten jederzeit ohne Release veröffentlicht werden (`NEWS.md`), z. B. um ein Update anzukündigen.

## Was Spieler bekommen
`ROECommunityLauncher-<Version>-win-x64.zip`: ein Programmordner (keine einzelne EXE), lauffähig ohne installiertes .NET:
`ROECommunityLauncher.exe`, die Programm-DLLs, `Config\`, `tools\voice\GCloudVoice.dll`.
Entpacken, `ROECommunityLauncher.exe` starten. Bei einem Update den Ordner ersetzen; Konten und Einstellungen liegen in `%APPDATA%` und bleiben erhalten.

## Prüfen (für Spieler und Tester)
- Prüfsummen: `Get-FileHash ROECommunityLauncher.exe -Algorithm SHA256` und mit `SHA256SUMS.txt` vergleichen. Die Transparenz-Seite im Launcher zeigt dieselben Werte.
- Herkunft: `gh attestation verify ROECommunityLauncher-<Version>-win-x64.zip --repo <owner>/<repo>`
- Selbst bauen: `build.cmd` aus dem Quellcode.

## Hinweise
- Ohne Code-Signing-Zertifikat zeigt Windows SmartScreen beim ersten Start „Unbekannter Herausgeber“. Ein Zertifikat ist optional und kostenpflichtig.
- Die Pipeline nutzt `checkout@v5`, `setup-dotnet@v5` und `attest-build-provenance@v3`; neue Hauptversionen bei Bedarf übernehmen.
