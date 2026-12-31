# ParadoxHelper

[![Build](https://github.com/KonH/ParadoxHelper/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/KonH/ParadoxHelper/actions/workflows/ci.yml) [![Latest version](https://img.shields.io/github/v/release/KonH/ParadoxHelper)](https://github.com/KonH/ParadoxHelper/releases/latest)

Desktop companion for Paradox strategy games on Windows. It reads your saves and game logs, shows the state of your country and goal progress, and lets an AI agent (Claude Code or Codex) advise you using game-aware tools. No debug mode is needed, and achievements stay enabled.

Supported games: Europa Universalis V. Status: early release. [Website](https://konh.github.io/paradox-helper/).

![Dashboard with the key metrics of a Novgorod campaign](site/images/key-metrics.png)

## Features

- **Dashboard:** treasury and monthly balance, debt, stability, population, levies, army, manpower, war exhaustion, estates, active wars, diplomacy and the age of the data. It reloads after each new save.
- **Goals:** checklists with tips: get out of debt, prepare for war, stabilize estates, expand, secure diplomacy. **Ask the advisor** sends the open checks to the chat. [Extensions](docs/eu5-extensions.md) add your own goals.
- **Health:** warnings about weak spots, ordered by severity.
- **Save diff and events:** what changed between two saves, and world events from the current game log.
- **Quick prompts:** one click starts a new chat: review the economy, war readiness, estates, expansion, diplomacy, save comparison, becoming a great power, the weakest enemy, the best trade, and export production on own or imported goods.
- **Agent chat:** ask Claude Code or Codex about your campaign. Choose the model, effort and answer language. Run several sessions side by side. Answers show tables and Mermaid charts.
- **Overlay:** an optional click-through panel over the game with the current goal, alerts and data age.
- **MCP server:** the same game tools in your own Claude Code or Codex, installed from Settings.

## Screenshots

| Goals | Quick prompts |
|---|---|
| ![Prepare for war checklist](site/images/goals-prepare-for-war.png) | ![List of quick prompts](site/images/quick-prompts.png) |

| Review my economy (Claude, English, still answering) | Expansion advice (Codex, German) | "How to unite France?" (Claude, French) |
|---|---|---|
| ![Claude answering the economy quick prompt](site/images/chat-economy-claude-en.png) | ![Codex answer to the expansion quick prompt in German](site/images/chat-expansion-codex-de.png) | ![Claude answer about uniting France in French](site/images/chat-unite-france-claude-fr.png) |

## Getting started

1. Download [`ParadoxHelper.exe`](https://github.com/KonH/ParadoxHelper/releases/latest/download/ParadoxHelper.exe) and run it from any folder: the one file is the whole app. .NET is not required. The build is not code-signed, so Windows may ask you to confirm the first start. The first start of a version takes a few seconds longer, because the app unpacks itself into `%TEMP%\.net\ParadoxHelper\` (about 110 MB; safe to delete while the app and agents are closed).
2. Play Europa Universalis V until it writes a save. Turn on autosaves to keep the data fresh.
3. For the agent chat, install [Claude Code](https://code.claude.com/docs) or [Codex](https://developers.openai.com/codex/cli) and sign in. On the **Agent chat** page, choose the agent and press **Start**, or use a quick prompt afterwards.

Coming from the earlier zip release: run the new exe, then press **Install in Claude Code / Codex** again in Settings if you used it, and delete the old folder.

## Settings

Changes are saved as you make them.

- **Agent language:** Auto or one of the languages of the game. It applies from the next chat session.
- **Overlay:** off by default. Default hotkeys: `Ctrl+Shift+O` shows or hides it, `Ctrl+Shift+I` switches between click-through and interactive. Use windowed or borderless mode in the game.
- **EU5 install folder:** found through Steam; set it only for another location.
- **Install in Claude Code / Codex:** adds the `paradox-helper` MCP server (`ParadoxHelper.exe mcp`) and the advisor skills to your own agent. Install again after moving or renaming the exe.

## What it reads and sends

ParadoxHelper only reads saves, logs and, for levy estimates and some advice, the data files of the installed game (for example, which locations form an area). It never writes to the game or save folders, never touches the game's memory and never sends it input. Ironman and binary saves are decoded locally with the bundled rakaly.

The dashboard works offline. When you use the agent chat, your messages and the campaign data the agent asks for go to that agent's provider, under your own account.

## MCP server from a clone

Claude Code and Codex started in the repository root get the `paradox-helper` MCP server from the committed `.mcp.json`, `.claude/settings.json` and `.codex/config.toml`. Windows only.

- Prerequisites: the .NET 10 SDK, and internet on the first start (NuGet packages; rakaly from GitHub through `tools/fetch-rakaly.ps1`, which checks its pinned SHA256).
- The only step left to you is trusting the folder: each agent asks once. The server and its tools, which only read, are then allowed without further prompts. For that reason it loads only the plugins of the repository, not those in your plugins folder. Codex on a new machine also asks once to set up its Windows sandbox.
- `tools/mcp.ps1` builds the working tree into `artifacts/mcp/` on every start, apart from the normal `bin/` and `obj/`. The first build can take a minute: Claude Code does not hold your first message for it, so check `/mcp` if the tools are missing.
- Inside the clone this server replaces a `paradox-helper` installed from Settings.

Checked with Claude Code 2.1.358 and codex-cli 0.180.0. Tools: [docs/mcp-tools.md](docs/mcp-tools.md).

## Development

Architecture and contracts: [docs/architecture.md](docs/architecture.md). Metrics, goals and health rules: [docs/eu5-goals.md](docs/eu5-goals.md). Save format: [docs/eu5-save-format.md](docs/eu5-save-format.md). Commands and conventions: [AGENTS.md](AGENTS.md).

```powershell
git lfs pull
powershell -ExecutionPolicy Bypass -File tools/fetch-rakaly.ps1
dotnet build ParadoxHelper.slnx
dotnet test ParadoxHelper.slnx --filter "Category!=Integration&Category!=Developer"
```

Self-contained Windows publish: `powershell -ExecutionPolicy Bypass -File tools/publish.ps1` (output: `artifacts\win-x64\ParadoxHelper.exe`).

## Releases

The project version lives in `Directory.Build.props` as the `<Version>` element. The client shows that value on the sidebar and the Diagnostics page.

To release a version:

1. Set the new `<Version>` (`X.Y.Z`) in `Directory.Build.props`, commit and push it to `main`.
2. When CI is green, tag that commit `v<Version>` and push the tag.

Nothing else is edited or redeployed. The Release workflow checks that the tag matches `<Version>`, runs the tests, builds `ParadoxHelper.exe` and creates the GitHub Release with it. The notes are [.github/release-notes.md](.github/release-notes.md) plus the commit subjects since the previous version tag. The asset name carries no version, and the readme, docs and site link to `releases/latest`, so they always offer the newest release. The workflow never changes the repository.

## Diagnostic logs

ParadoxHelper writes its own diagnostic logs under the app data directory, not into the game folders:

- Default: `%LOCALAPPDATA%\ParadoxHelper\logs\`
- Override: set `PARADOX_HELPER_DATA_DIR` to an absolute path before start; logs then go to `<PARADOX_HELPER_DATA_DIR>\logs\`

Each client start opens a new `paradoxhelper.log`. The previous current file is renamed to `paradoxhelper-yyyyMMdd-HHmmssfff.log`. Up to 10 rotated files are kept.

These files are not EU5 logs. Europa Universalis V writes `game.log` and `debug.log` under `Documents\Paradox Interactive\Europa Universalis V\logs\`.

The Diagnostics page has **Open logs folder**. If that folder cannot be opened, the page shows an error.

## License

MIT. Bundles [rakaly](https://github.com/rakaly/cli) (MIT) for save decoding.

ParadoxHelper is unofficial and is not affiliated with Paradox Interactive.
