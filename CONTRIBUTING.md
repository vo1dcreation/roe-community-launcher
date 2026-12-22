# Contributing

Thanks for helping with the RoE Community Launcher! Every contribution counts: a bug report, a better translation, an idea or a pull request.

## Ways to help

- **Translations:** All launcher texts are in [`tools/i18n/texts.json`](tools/i18n/texts.json), one entry per text with `en`, `de`, `zh`, `ru` and `ar`. Fix what sounds wrong in your language and open a pull request. Placeholders like `{0}` must stay. After editing, run `python tools/i18n/gen.py` (it generates `ROECommunityLauncher/Services/Strings.cs`); the [texts check](.github/workflows/texts-check.yml) verifies this on every pull request.
- **Bugs:** Use the bug report template. A log helps a lot: click *Show log* at the bottom of the launcher window, or attach it via *Report a problem* in the launcher.
- **Ideas:** Use the roadmap in the launcher (vote and comment) or open a [discussion](https://github.com/vo1dcreation/roe-community-launcher/discussions).
- **Code:** Pick an issue labelled `good first issue` and say in the issue that you are working on it.

## Building

- Windows 10/11, Visual Studio 2022 or 2026 with the ".NET desktop development" workload (.NET SDK 11).
- Open `ROECommunityLauncher.sln` and press F5.
- `build.cmd` builds a package like the release pipeline (output in `publish\ROECommunityLauncher`).
- Every push builds on GitHub Actions; the artifact `ROECommunityLauncher-build` contains a ready-to-run test build.

## Pull requests

- Keep changes focused, one topic per pull request.
- UI texts always in all five languages (if you only speak one, add English and say so; we will translate the rest).
- No new network connections without an entry in [TRANSPARENCY.md](TRANSPARENCY.md).
- No game files, no Tencent artwork, no secrets or tokens in the repository.
- The maintainer reviews every pull request before merging.

By contributing you agree that your contribution is licensed under the GPL-3.0 like the rest of the source code.

## Tests

Dieser Abschnitt ist auf Deutsch, weil er sich an die Maintainer richtet.

- **Unit-Tests lokal:** `dotnet test tests/ROECommunityLauncher.Tests/ROECommunityLauncher.Tests.csproj -c Release`. Auf GitHub läuft derselbe Aufruf im Workflow „Tests“ bei jedem Pull Request und Push auf `main`.
- **Oberflächen-Check:** auf GitHub unter Actions den Workflow „Oberflächen-Check“ wählen und „Run workflow“ klicken. Der Launcher startet pro Sprache im Testmodus mit Beispieldaten, macht Screenshots (1440x900 und 1440x860) und Claude prüft sie auf abgeschnittenen Text, Überlappungen, fehlende Übersetzungen und kaputtes RTL. Bericht in der Zusammenfassung des Laufs, alle Bilder im Artefakt `ui-check-results`.
- **Secret:** Für die Claude-Prüfung muss unter Settings → Secrets and variables → Actions das Secret `ANTHROPIC_API_KEY` angelegt sein. Fehlt es, läuft der Check ohne Claude und weist darauf hin. Mit dem Haken „review“ aus bleibt Claude ebenfalls aus.
- **Kosten:** Pro Screenshot gibt es eine Anfrage. Was ein Lauf kostet, hängt also von der Zahl der Screenshots ab (Sprachen × Größen × Seiten); der Bericht nennt am Ende den Token-Verbrauch.

## Code of conduct

Be kind and respectful. No harassment, no cheats, no piracy. We are all here because we love this game.
