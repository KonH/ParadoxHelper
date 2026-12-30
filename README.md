# ParadoxHelper

[![Build](https://github.com/KonH/ParadoxHelper/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/KonH/ParadoxHelper/actions/workflows/ci.yml) [![Latest version](https://img.shields.io/github/v/release/KonH/ParadoxHelper)](https://github.com/KonH/ParadoxHelper/releases)

Desktop assistant for Paradox strategy games. Reads your saves and game logs (no debug mode, achievements stay enabled), shows the state of your country and goal progress, and lets an AI agent (Claude Code for now) advise you using game-aware tools.

Supported games: Europa Universalis V.

Status: in development.

See `docs/architecture.md`.

## Version

The project version lives in `Directory.Build.props` as the `<Version>` element. The client shows that value on the sidebar and the Diagnostics page.

To bump the patch number locally, increment `<Version>` (for example `0.1.0` to `0.1.1`). The GitHub Release workflow can do the same bump on `workflow_dispatch` when **Bump the patch version** is enabled: it rewrites `<Version>` in `Directory.Build.props` and commits that file. Tag builds (`v*`) use the version already in the repository.

## Diagnostic logs

ParadoxHelper writes its own diagnostic logs under the app data directory, not into the game folders:

- Default: `%LOCALAPPDATA%\ParadoxHelper\logs\`
- Override: set `PARADOX_HELPER_DATA_DIR` to an absolute path before start; logs then go to `<PARADOX_HELPER_DATA_DIR>\logs\`

Each client start opens a new `paradoxhelper.log`. The previous current file is renamed to `paradoxhelper-yyyyMMdd-HHmmssfff.log`. Up to 10 rotated files are kept.

These files are not EU5 logs. Europa Universalis V writes `game.log` and `debug.log` under `Documents\Paradox Interactive\Europa Universalis V\logs\`.

The Diagnostics page has **Open logs folder**. If that folder cannot be opened, the page shows an error.

## Builds

- Self-contained Windows publish: `powershell -ExecutionPolicy Bypass -File tools/publish.ps1` (output under `artifacts\`)
- Local NativeAOT publish: `powershell -ExecutionPolicy Bypass -File tools/publish-nativeaot.ps1` (output under `.tmp\native-aot\`)

## License

MIT. Bundles [rakaly](https://github.com/rakaly/cli) (MIT) for save decoding.
