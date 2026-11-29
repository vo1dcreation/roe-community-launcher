# Release und Updates

## Empfehlung: GitHub statt eigenem Webserver
Für den Launcher selbst reicht GitHub, ein eigener Webserver ist nicht nötig:
- **Pipeline:** GitHub Actions baut die Dateien aus einem bestimmten Commit. Niemand baut auf dem eigenen PC, das Build-Protokoll ist öffentlich.
- **Nachweis:** Prüfsummen (`SHA256SUMS.txt`) und eine Build-Bescheinigung belegen, dass die Dateien aus genau diesem Quellcode stammen.
- **Updates:** Der Launcher fragt beim Start die neueste Version unter GitHub Releases ab. Nach Bestätigung durch den Spieler lädt er das Paket, prüft Signatur und Prüfsumme, tauscht die Programmdateien aus und startet neu (siehe unten).
- **Kosten:** Für öffentliche Repositories kostenlos.

Ein eigener Webserver wird erst für die Spieldateien gebraucht (Download-Modul), und auch das erst nach Freigabe durch den Rechteinhaber.

## Einmalig einrichten
1. Öffentliches GitHub-Repository anlegen, z. B. `vo1dcreation/roe-community-launcher`, und den Projektordner hochladen.
2. In `ROECommunityLauncher\Config\launcher.json` eintragen:
   - `"updateRepo": "vo1dcreation/roe-community-launcher"`
   - `"sourceUrl": "https://github.com/vo1dcreation/roe-community-launcher"`
   - `"newsUrl": "https://raw.githubusercontent.com/vo1dcreation/roe-community-launcher/main/news/news.json"`
3. Unter Settings → Actions → General „Workflow permissions: Read and write“ erlauben.

## Signatur der Updates (ab 0.17)
Die Pipeline baut, signiert wird **nicht** auf GitHub: Der private Schlüssel liegt nur beim Herausgeber. Wer das GitHub-Konto oder die Pipeline übernimmt, kann damit kein Update an die Spieler verteilen, denn der Launcher installiert per Klick nur, wenn `SHA256SUMS.txt` mit dem eingebauten öffentlichen Schlüssel (`UpdateService.ReleaseKey`) signiert ist. Fehlt die Signatur oder stimmt sie nicht, gibt es nur den Link zur Release-Seite.

Werkzeug: [`tools/release-signing/signer.html`](tools/release-signing/signer.html) lokal speichern und im Browser öffnen (läuft offline, WebCrypto, ECDSA P-256).
- **Einmalig:** „Schlüssel erzeugen“ → `roe-release-key.json` (mit Passwort verschlüsselt) sicher aufbewahren, nie hochladen. Den angezeigten öffentlichen Schlüssel in `UpdateService.ReleaseKey` eintragen.
- **Pro Release:** siehe Schritt 6 unten.
- **Aktueller öffentlicher Schlüssel** (ab 0.17 im Launcher eingebaut):
  `MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEMlPqV8jHswtxEAMJmAxHaB5zZWDLnlro2ynG+YDxvI6fUnJwcuOfvh0c0uqw1I7X/JAnCERZH7gGa21TWTxE+Q==`
- **Schlüssel verloren:** neuen Schlüssel erzeugen, eintragen, Release bauen. Spieler müssen diese eine Version von Hand installieren.

Die Actions in den Workflows sind per Commit-SHA gepinnt (Version als Kommentar dahinter). Neue Versionen nur nach Prüfung übernehmen: SHA des Tags ermitteln (`git ls-remote --tags https://github.com/actions/<name>`) und beide Angaben ersetzen.

## Ein Release veröffentlichen
1. Version in `ROECommunityLauncher\ROECommunityLauncher.csproj` (`<Version>`) erhöhen und committen (beim ersten Release: 0.6.0, bereits gesetzt).
2. Auf GitHub im Repository: **Releases → Draft a new release**.
3. **Choose a tag** → neuen Tag eintippen, z. B. `v0.6.0` → „Create new tag on publish“.
4. Titel z. B. `RoE Community Launcher 0.6.0`, optional „Generate release notes“, dann **Publish release**.
5. Die Pipeline (`.github/workflows/release.yml`) startet automatisch (Reiter **Actions**), baut den Launcher und hängt nach einigen Minuten
   `ROECommunityLauncher-0.9.1-windows.zip` und `SHA256SUMS.txt` an das Release.
6. **Signieren:** `SHA256SUMS.txt` vom Release laden, in `signer.html` mit der Schlüsseldatei signieren und die erzeugte `SHA256SUMS.txt.sig` an das Release hängen (Release bearbeiten → Datei hineinziehen → Update release).
7. Spieler mit älterer Version sehen beim nächsten Start den Hinweis „Version x ist verfügbar“.

Der Tag muss zur Version in der `.csproj` passen (`v0.6.0` ↔ `0.6.0`); die Pipeline setzt die Version aus dem Tag.

## So funktioniert das Update aus Spielersicht
1. Ihr veröffentlicht ein neues Release (z. B. `v0.9.0`, **nicht** als Pre-release, „Set as the latest release“ angehakt). Die Pipeline hängt ZIP und `SHA256SUMS.txt` an.
2. Beim nächsten Start fragt der Launcher bei GitHub nach der neuesten Version und fragt einmalig: „Version 0.9.0 ist verfügbar. Jetzt aktualisieren?“
3. Zusätzlich erscheinen eine Hinweisleiste auf der Spielen-Seite und der Knopf „Update auf 0.9.0“ in der Seitenleiste, bis aktualisiert wurde.
4. „Jetzt aktualisieren“: Signaturprüfung → Download mit Fortschritt → Prüfsummenkontrolle → Austausch der Programmdateien → automatischer Neustart → Meldung „Update abgeschlossen“.
5. Konten, Einstellungen und Neuigkeiten-Stand liegen in `%APPDATA%` und bleiben erhalten.

Wichtig:
- Die Pipeline muss die Dateien angehängt haben, bevor Spieler starten (ein paar Minuten nach „Publish“). Vorher zeigt der Launcher nur „Was ist neu?“.
- Liegt der Launcher in einem schreibgeschützten Ordner (z. B. „Programme“), schlägt das Update mit einem Hinweis fehl; dann manuell aktualisieren oder den Launcher in einen eigenen Ordner entpacken.
- Während das Spiel läuft, wird nicht aktualisiert.
- Updates aus Releases vor 0.8 (z. B. 0.7) müssen einmalig von Hand installiert werden; ab 0.8 geht es per Klick.
- **Neue Version gefahrlos testen:** Release zuerst als **Pre-release** veröffentlichen. Die Pipeline baut trotzdem, Spieler sehen es aber noch nicht (der Launcher ignoriert Pre-releases). Wenn unter **Actions** der Haken grün ist und ZIP + `SHA256SUMS.txt` am Release hängen: `SHA256SUMS.txt.sig` erzeugen und anhängen, dann Release bearbeiten, „Set as a pre-release“ abwählen, „Set as the latest release“ anhaken, speichern.

## Was Spieler bekommen
`ROECommunityLauncher-<Version>-windows.zip`, lauffähig ohne installiertes .NET. Ab 0.9.1 enthält der Ordner:
`ROECommunityLauncher.exe` (zum Starten) mit drei zugehörigen Programmdateien (`.dll`, `.deps.json`, `.runtimeconfig.json`), `Config\` (Server, Einstellungen, mitgelieferte News), `runtime\` (.NET-Laufzeit von Microsoft) und `tools\voice\GCloudVoice.dll`.
Wer per Klick von 0.8 aktualisiert, dessen alte Laufzeit-DLLs entfernt der Launcher beim ersten Start von selbst.
**Wechsel von 0.8/0.9.0 auf 0.9.1:** Das Paket heißt ab 0.9.1 `…-windows.zip`. Launcher 0.8 finden es deshalb nicht und öffnen stattdessen die Download-Seite. Das ist Absicht: Die neue Version muss einmalig **in einen neuen, leeren Ordner** entpackt werden (alte Laufzeitdateien im Ordner würden den Start verhindern). Ab 0.9.1 geht es wieder per Klick.
Die Pipeline startet jedes Paket vor dem Veröffentlichen einmal testweise (Schritt „Starttest“); startet es nicht, wird nichts an das Release gehängt.
Entpacken, `ROECommunityLauncher.exe` starten. Bei einem Update den Ordner ersetzen; Konten und Einstellungen liegen in `%APPDATA%` und bleiben erhalten.

## Prüfen (für Spieler und Tester)
- Prüfsummen: `Get-FileHash ROECommunityLauncher.exe -Algorithm SHA256` und mit `SHA256SUMS.txt` vergleichen. Die Transparenz-Seite im Launcher zeigt dieselben Werte.
- Herkunft: `gh attestation verify ROECommunityLauncher-<Version>-windows.zip --repo <owner>/<repo>`
- Selbst bauen: `build.cmd` aus dem Quellcode.

## Hinweise
- Ohne Code-Signing-Zertifikat zeigt Windows SmartScreen beim ersten Start „Unbekannter Herausgeber“. Ein Zertifikat ist optional und kostenpflichtig.
- Die Pipeline nutzt `checkout` v5.1.0, `setup-dotnet` v5.4.0 und `attest-build-provenance` v3.2.0, jeweils per Commit-SHA gepinnt.
