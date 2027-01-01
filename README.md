<p align="center">
  <img src="docs/images/banner.png" alt="RoE Community Launcher: play Ring of Elysium again on the community servers" width="100%">
</p>

<p align="center">
  <a href="https://github.com/vo1dcreation/roe-community-launcher/releases/latest"><img alt="Latest version" src="https://img.shields.io/github/v/release/vo1dcreation/roe-community-launcher?label=version&color=ff9800&style=for-the-badge"></a>
  <a href="https://github.com/vo1dcreation/roe-community-launcher/releases"><img alt="Downloads" src="https://img.shields.io/endpoint?url=https%3A%2F%2Froelauncher.com%2Fapi%2Fdownloads.php&style=for-the-badge"></a>
  <a href="https://github.com/vo1dcreation/roe-community-launcher/stargazers"><img alt="Stars" src="https://img.shields.io/github/stars/vo1dcreation/roe-community-launcher?color=ff9800&style=for-the-badge"></a>
  <a href="https://discord.gg/ringofelysium"><img alt="Discord" src="https://img.shields.io/badge/Discord-join-5865F2?logo=discord&logoColor=white&style=for-the-badge"></a>
  <br>
  <img alt="Windows 10/11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?logo=windows&logoColor=white">
  <a href="LICENSE"><img alt="License GPL-3.0" src="https://img.shields.io/github/license/vo1dcreation/roe-community-launcher?color=555"></a>
  <img alt="5 languages" src="https://img.shields.io/badge/languages-EN%20%7C%20DE%20%7C%20ZH%20%7C%20RU%20%7C%20AR-555">
  <a href="TRANSPARENCY.md"><img alt="Transparent builds" src="https://img.shields.io/badge/builds-transparent-2ea44f"></a>
</p>

<p align="center">
  <b>Ring of Elysium is back.</b> The free Community Launcher takes you to the Ring of Elysium community servers.<br>
  Friends, chat, live matches, leaderboard, player profiles and a lounge for the wait, all in one window.
</p>

<p align="center">
  <a href="https://github.com/vo1dcreation/roe-community-launcher/releases/latest"><b>⬇ Download the latest version</b></a>
  &nbsp;·&nbsp; <a href="https://roelauncher.com/">Website</a>
  &nbsp;·&nbsp; <a href="https://discord.gg/ringofelysium">Discord</a>
  &nbsp;·&nbsp; <a href="README.de.md">Deutsch</a>
  &nbsp;·&nbsp; <a href="README.ar.md">العربية</a>
</p>

> ⭐ **Like the launcher?** A star on GitHub helps other players find it.<br>
> 🌍 **Speak another language?** [Help translate](#help-translate), no programming needed.

---

## Screenshots

<p align="center">
  <img src="docs/images/screen-play.jpg" alt="Play page with server status, live players and Twitch streams" width="49%">
  <img src="docs/images/screen-profile.jpg" alt="Player profile with banner, country, languages and leaderboard placements" width="49%">
</p>
<p align="center">
  <img src="docs/images/screen-solitaire.jpg" alt="Solitaire with daily challenge in the lounge" width="49%">
  <img src="docs/images/screen-minesweeper.jpg" alt="Minesweeper in RoE style in the lounge" width="49%">
</p>

## Features

| | |
|---|---|
| 🎮 **Play with one click** | Choose server and account, click Play. The launcher prepares everything and puts the original game files back afterwards. Start through Steam if you like, so it tracks your playtime. |
| 👥 **Friends and chat** | See who is online and in which match, whisper, join the world chat, get notified when friends start playing. |
| 📡 **Live server status** | Players online, in queue and in matches per region, running matches with mode, map and zone, open custom lobbies. |
| 🏆 **Leaderboard and profiles** | Every placement at a glance. Your profile with banner, country flag, languages, links and stats. |
| ✉️ **Mailbox** | Write to other players, even when they are offline. You decide who may write to you. |
| 🃏 **Lounge** | Solitaire with a daily challenge and leaderboard, Minesweeper in RoE style. Pauses as soon as the game starts. |
| 📰 **News, events and streams** | Event countdowns in your local time, community news, the most watched Ring of Elysium streams on Twitch. |
| 🛡️ **Transparent and safe** | Open source, verified updates with rollback, optional firewall rules, and a page that lists exactly what the launcher sends where. |
| 🌍 **Five languages** | English, German, Chinese, Russian and Arabic (right to left), switchable at any time. |

## Get started

1. **Get the game:** install Ring of Elysium from your Steam library (Windows only).
2. **Download** `ROECommunityLauncher-<version>-windows.zip` from the [latest release](https://github.com/vo1dcreation/roe-community-launcher/releases/latest).
3. **Unpack** it into its own empty folder (not under "Program Files") and start `ROECommunityLauncher.exe`. Nothing needs to be installed, the .NET runtime is included.
4. **Create an account, pick your game folder, click Play.** New versions install themselves with one click.

> **Windows warning?** Releases are not code-signed yet. SmartScreen: *More info → Run anyway*. You can check every file yourself: each release has `SHA256SUMS.txt` and a build provenance attestation, see [TRANSPARENCY.md](TRANSPARENCY.md).

## Help and community

- **Discord:** [discord.gg/ringofelysium](https://discord.gg/ringofelysium) for questions, events and game nights.
- **Something broken?** In the launcher: *Settings → Help → Report a problem*, or on the [website](https://roelauncher.com/report.php).
- **Ideas:** vote and comment on the roadmap inside the launcher, or open a [discussion](https://github.com/vo1dcreation/roe-community-launcher/discussions).

## Help translate

The launcher speaks English, German, Chinese, Russian and Arabic. Native speakers make the difference between "understandable" and "feels right". These are open right now:

| | What | Issue |
|---|---|---|
| 🌍 | Add a new language (Spanish, Portuguese, Polish, Turkish, ...) | [#4](https://github.com/vo1dcreation/roe-community-launcher/issues/4) |

**How it works, right in your browser:**
1. Comment on the issue so nobody does the same work twice.
2. Open [`tools/i18n/texts.json`](tools/i18n/texts.json) and click the pencil icon. GitHub makes a copy for you.
3. Fix the entries of your language (`ru`, `ar`, ...). Keep placeholders like `{0}` and line breaks `\n`.
4. Click *Commit changes* → *Propose changes* → *Create pull request*. Done, we take care of the rest.

Everyone whose translation is merged is named under [Credits](#credits).

## Contributing

Help is very welcome, no matter if you write code or not:

- **Translations:** see [Help translate](#help-translate) above.
- **Ideas:** a third lounge game is wanted, suggest one in [#5](https://github.com/vo1dcreation/roe-community-launcher/issues/5).
- **Bugs and ideas:** open an [issue](https://github.com/vo1dcreation/roe-community-launcher/issues/new/choose).
- **Code:** look for issues labelled [`good first issue`](https://github.com/vo1dcreation/roe-community-launcher/labels/good%20first%20issue).

See [CONTRIBUTING.md](CONTRIBUTING.md) for how to build and test.

## Credits

- Developed by **vo1dhaX**: [void-creation.de](https://www.void-creation.de)
- Technology, protocol and servers: **Barrufet** ([mschnati](https://github.com/mschnati), [roe-os-client](https://github.com/mschnati/roe-os-client))
- Simplified Chinese review: [johnchinesetranslator-ui](https://github.com/johnchinesetranslator-ui) ([#6](https://github.com/vo1dcreation/roe-community-launcher/pull/6))
- Arabic review: [zeyadsleem](https://github.com/zeyadsleem) ([#8](https://github.com/vo1dcreation/roe-community-launcher/pull/8), [#9](https://github.com/vo1dcreation/roe-community-launcher/pull/9), [#11](https://github.com/vo1dcreation/roe-community-launcher/pull/11))
- Russian review: [johnprox](https://github.com/johnprox) ([#10](https://github.com/vo1dcreation/roe-community-launcher/pull/10))

## Uninstall

The launcher is not installed, it runs from its folder:
1. In the settings turn off "Start with Windows" and click "Remove all rules" under Firewall.
2. Quit the launcher (tray icon → Quit).
3. Delete the launcher folder and `%APPDATA%\ROECommunityStarter` (settings, logs, Solitaire).

The game folder stays unchanged.

## Code signing policy

Releases are not code-signed yet; a code signing certificate for open source developers is being arranged. Until then every release is verifiable: build provenance attestation and `SHA256SUMS.txt`, see [TRANSPARENCY.md](TRANSPARENCY.md).

**Team roles**
- Committers and reviewers: [vo1dhaX](https://github.com/vo1dcreation) (maintainer). Contributions from others (pull requests) are reviewed by the maintainer before they are merged.
- Approvers: [vo1dhaX](https://github.com/vo1dcreation). Every release is approved by hand.
- Development is assisted by an AI coding assistant (Claude by Anthropic), working on behalf of the maintainer; all changes go through this repository and its public history.

**What gets signed:** only `ROECommunityLauncher.exe` and `ROECommunityLauncher.dll`, built by GitHub Actions from this repository ([release workflow](.github/workflows/release.yml)). Bundled third-party files (the .NET runtime by Microsoft, already signed by Microsoft; `tools/voice/GCloudVoice.dll` from the open-source project [roe-os-client](https://github.com/mschnati/roe-os-client)) are not signed by us.

**Privacy policy:** This program connects to the game server you choose, checks GitHub for updates (can be turned off), and, for the community features (avatars, roadmap, online Solitaire, player profiles, mailbox, streams), to our support site. The community features can be turned off in the settings; a notice is shown on first start. Everything the launcher sends and stores is listed in [TRANSPARENCY.md](TRANSPARENCY.md); privacy policy of the support site: https://roelauncher.com/privacy.php

## License

Source code: GNU General Public License v3.0, see [LICENSE](LICENSE), like Barrufet's [roe-os-client](https://github.com/mschnati/roe-os-client), whose join logic the launcher ports to C# and whose voice chat DLL it ships.

The avatars, profile banners, logo, icon, wallpaper, animated background (`Assets/Scene/`) and lounge graphics are © vo1dhaX and excluded from the GPL-3.0; use outside the launcher only with permission. Fonts and trademarks: [THIRD_PARTY.md](THIRD_PARTY.md).

Ring of Elysium and related trademarks belong to their respective owners. This is a non-commercial community project and is not affiliated with or endorsed by them.
