# ParadoxHelper

[![Build](https://github.com/KonH/ParadoxHelper/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/KonH/ParadoxHelper/actions/workflows/ci.yml) [![Latest version](https://img.shields.io/github/v/release/KonH/ParadoxHelper)](https://github.com/KonH/ParadoxHelper/releases)

Desktop companion for Paradox strategy games on Windows. It reads your saves and game logs, shows the state of your country and goal progress, and lets an AI agent (Claude Code or Codex) advise you using game-aware tools. No debug mode is needed, and achievements stay enabled.

Supported games: Europa Universalis V. Status: in development.

## Features

- **Dashboard:** finances, stability, military, estates and the age of the data, refreshed after each save.
- **Goals and health:** checklists with tips for goals such as preparing for war, and warnings about weak spots. [Extensions](docs/eu5-extensions.md) add your own goals.
- **Save diff and events:** what changed between two saves, and world events from the current session.
- **Agent chat:** ask Claude Code or Codex about your campaign. Choose the model, effort and answer language, or start from a quick prompt.
- **Overlay:** an optional click-through panel over the game with the current goal and alerts.
- **MCP server:** the same game tools in your own Claude Code or Codex, installed from Settings.

## Getting started

1. Download `ParadoxHelper-win-x64.zip` from [Releases](https://github.com/KonH/ParadoxHelper/releases), extract it and run `ParadoxHelper.exe`. .NET is not required.
2. Play Europa Universalis V until it writes a save. Turn on autosaves to keep the data fresh.
3. For the agent chat, install [Claude Code](https://code.claude.com/docs) or [Codex](https://developers.openai.com/codex/cli) and sign in.

## What it reads and sends

ParadoxHelper only reads saves, logs and, for some advice, the data files of the installed game (for example, which locations form an area). It finds the Steam install itself; set another folder in **Settings > EU5 install folder**. It never writes to the game or save folders, never touches the game's memory and never sends it input. Ironman and binary saves are decoded locally with the bundled rakaly.

The dashboard works offline. When you use the agent chat, your messages and the campaign data the agent asks for go to that agent's provider, under your own account.

## MCP server from a clone

Claude Code and Codex started in the repository root get the `paradox-helper` MCP server from the committed `.mcp.json`, `.claude/settings.json` and `.codex/config.toml`. Windows only.

- Prerequisites: the .NET 10 SDK, and internet on the first start (NuGet packages; rakaly from GitHub through `tools/fetch-rakaly.ps1`, which checks its pinned SHA256).
- The only step left to you is trusting the folder: each agent asks once. The server and its tools, which only read, are then allowed without further prompts. For that reason it loads only the plugins of the repository, not those in your plugins folder. Codex on a new machine also asks once to set up its Windows sandbox.
- `tools/mcp.ps1` builds the working tree into `artifacts/mcp/` on every start, apart from the normal `bin/` and `obj/`. The first build can take a minute: Claude Code does not hold your first message for it, so check `/mcp` if the tools are missing.
- Inside the clone this server replaces a `paradox-helper` installed from Settings.

Checked with Claude Code 2.1.358 and codex-cli 0.180.0.

## Development

Architecture and contracts: [docs/architecture.md](docs/architecture.md). Commands and conventions: [AGENTS.md](AGENTS.md).

```powershell
git lfs pull
powershell -ExecutionPolicy Bypass -File tools/fetch-rakaly.ps1
dotnet build ParadoxHelper.slnx
dotnet test ParadoxHelper.slnx --filter "Category!=Integration&Category!=Developer"
```

## Version

The project version lives in `Directory.Build.props` as the `<Version>` element. The client shows that value on the sidebar and the Diagnostics page.

To release a version:

1. Set the new `<Version>` (for example `0.1.1`) and commit it.
2. Tag that commit `v0.1.1` and push the tag.

The Release workflow checks that the tag matches `<Version>`, runs the tests, builds the Windows zip and creates a GitHub Release with `ParadoxHelper-win-x64.zip`. It never changes the repository.

## Diagnostic logs

ParadoxHelper writes its own diagnostic logs under the app data directory, not into the game folders:

- Default: `%LOCALAPPDATA%\ParadoxHelper\logs\`
- Override: set `PARADOX_HELPER_DATA_DIR` to an absolute path before start; logs then go to `<PARADOX_HELPER_DATA_DIR>\logs\`

Each client start opens a new `paradoxhelper.log`. The previous current file is renamed to `paradoxhelper-yyyyMMdd-HHmmssfff.log`. Up to 10 rotated files are kept.

These files are not EU5 logs. Europa Universalis V writes `game.log` and `debug.log` under `Documents\Paradox Interactive\Europa Universalis V\logs\`.

The Diagnostics page has **Open logs folder**. If that folder cannot be opened, the page shows an error.

## Builds

- Self-contained Windows publish: `powershell -ExecutionPolicy Bypass -File tools/publish.ps1` (output under `artifacts\`)

## License

MIT. Bundles [rakaly](https://github.com/rakaly/cli) (MIT) for save decoding.

ParadoxHelper is unofficial and is not affiliated with Paradox Interactive.
