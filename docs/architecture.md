# Architecture

## Data sources (no debug mode, no game interference)

- Saves: `<Documents>/Paradox Interactive/Europa Universalis V/save games/*.eu5` (Documents may be redirected, resolve via `Environment.SpecialFolder.MyDocuments`). Binary format: `SAV0...` header, binary metadata, ZIP with `gamestate` and `string_lookup`.
- Decoding: bundled [rakaly](https://github.com/rakaly/cli) CLI (`rakaly melt --to-stdout --retain <save>`) turns a binary or ironman save into Clausewitz plaintext (~460 MB for a late game). Paradox does not publish the token table, so rakaly must be updated after game patches.
- Logs: `<Documents>/Paradox Interactive/Europa Universalis V/logs/game.log` (global event feed) and `debug.log` (game state: main menu, loading, in game).
- Installed game files (read-only): rules and map data that saves do not contain. Only advice that needs them depends on the install; see [Installed game files](#installed-game-files).
- Data freshness is bounded by autosaves and manual saves; the UI shows the data age.

## Layout

```
src/
  ParadoxHelper.Core/                 non-UI contracts and shared paths: IPlugin, IGamePlugin, IAgentPlugin,
                                      IAgentSession, IConnectionCheck, PluginManifest, AppPaths
  ParadoxHelper.Ui/                   Avalonia UI contracts: IGameUi, IGameUiContext
  ParadoxHelper.App/                  Avalonia desktop app (ParadoxHelper.exe): shell, settings, plugin
                                      loading, connection status, agent chat, overlay window
  ParadoxHelper.Mcp/                  stdio MCP server: `ParadoxHelper.exe mcp`, and ParadoxHelper.Mcp for the
                                      repository launcher and tests; loads plugin core assemblies
                                      and exposes their [McpServerToolType] tools
  Plugins/ParadoxHelper.Eu5/          EU5 core: save locator/watcher, rakaly runner, Clausewitz reader,
                                      snapshot model + disk cache, log readers, installed game
                                      file reader, MCP tools, goal checks and analysis
  Plugins/ParadoxHelper.Eu5.Ui/       EU5 views: dashboard, goals, health, save diff, events, overlay panel
  Plugins/ParadoxHelper.Agents.Claude/ Claude Code session over `claude` stream-json
  Plugins/ParadoxHelper.Agents.Codex/  Codex session over `codex app-server`
skills/
  shared/<skill>/                     agent-independent skill text and references
  agents/<agent>/<skill>/             thin Claude and Codex wrappers that point to the shared text
site/                                 static docs site, published to konh.github.io/paradox-helper/
tests/
```

## Runtime layout

The App, the plugins (`plugins/<id>/` with `plugin.json`), `skills/`, and bundled `rakaly/rakaly.exe` inside the EU5 plugin folder form one folder: the build output (`tools/fetch-rakaly.ps1` populates `tools/rakaly/` for local builds). Plugins load from the built-in `plugins/` folder and from `%LOCALAPPDATA%/ParadoxHelper/plugins`, each in its own `AssemblyLoadContext`; contract assemblies (Core, Ui, Avalonia) are shared with the host. The MCP server loads only `CoreAssemblies`.

A manifest with `"extends": "<plugin id>"` is an extension of that plugin ([eu5-extensions.md](eu5-extensions.md)). `PluginLoader` loads it after the other plugins, in a context that takes the parent's core assemblies and their dependencies from the parent's context, so both see the same types. Its `uiAssemblies` are empty, it cannot extend another extension, and it never makes a plugin with the same id fail. Both hosts hand it to the parent's `IExtensibleGamePlugin.AddExtension` instead of looking for entry types; `Eu5Plugin` takes it as a whole or not at all (`Eu5Catalog`).

### Single executable

The release (`tools/publish.ps1`) is one self-contained `ParadoxHelper.exe`: users need no .NET install and can run it from any folder. It is a .NET single-file publish with `IncludeAllContentForSelfExtract` and compression: the first start of a build unpacks everything into `%TEMP%/.net/ParadoxHelper/<id>/` (or under `DOTNET_BUNDLE_EXTRACT_BASE_DIR`), later starts reuse it and restore files that temp cleanup removed. `AppContext.BaseDirectory` is that folder, so plugins, skills and rakaly are ordinary files; `Environment.ProcessPath` is the exe.

- The MCP server is a mode of the same executable: `ParadoxHelper.exe mcp` runs it over stdio, without a window and without touching the diagnostic log. The App gives this command to its chat agents and to **Install in Claude Code / Codex**.
- Never store a path into the extraction folder outside the app's own processes: it changes with every build and temp cleanup removes it. Agents get the exe path; skills are copied.
- A plugin library newer than the App copy it would load fails the build; fix it by referencing the newer version from `ParadoxHelper.App.csproj`.
- Plugins compile against `<DataDirectory>/sdk/` (`ParadoxHelper.Core.dll`, `ParadoxHelper.Ui.dll`, `ParadoxHelper.Eu5.dll`), which the App rewrites at start when it differs. A plugin with UI takes Avalonia from NuGet, in the version the App uses.
- The exe contains no debug symbols.

The App and the MCP server are separate processes; both read the EU5 snapshot through the on-disk snapshot cache, so a save is parsed once. A cache entry belongs to the EU5 plugin build that wrote it.

`AppPaths.DataDirectory` defaults to `%LOCALAPPDATA%/ParadoxHelper`. Set `PARADOX_HELPER_DATA_DIR` before starting a process to override it (tests and portable installations). The value must be an absolute path: a relative or blank value fails loudly, because the App and the MCP server start from different working directories and would otherwise use different data folders. This directory contains user plugins, `cache/eu5/`, and ParadoxHelper diagnostic logs in `logs/`; it does not change game save or log locations.

ParadoxHelper diagnostic logs are separate from EU5 `game.log` and `debug.log`. On each App start the client rotates `logs/paradoxhelper.log`: the previous current file is renamed to `logs/paradoxhelper-yyyyMMdd-HHmmssfff.log`, then a new current file is opened. A second App running at the same time does the same, and the first keeps writing to its renamed file. Up to 10 rotated files are kept; an expired file that is still in use or cannot be deleted is kept and reported in the new log and does not stop startup. If the logs folder cannot be created or the current file cannot be opened, the App shows an error dialog and exits. The Diagnostics page shows the project version from `<Version>` in `Directory.Build.props` and can open the diagnostic logs folder.

The project version source is `<Version>` in `Directory.Build.props`. Pushing a `v<version>` tag starts the Release workflow (`.github/workflows/release.yml`): it fails if the tag, `<Version>` and the published app version differ or are not `X.Y.Z`, runs unit tests, builds with `tools/publish.ps1`, runs integration tests with `PARADOX_HELPER_RELEASE_EXE` pointing to that exe, and creates a GitHub Release with it and with notes from `.github/release-notes.md` plus the commit subjects since the previous version tag. The workflow never commits or pushes.

The release asset is always `ParadoxHelper.exe`, and every page links to `releases/latest`, so a release needs only the version bump and the tag ([steps](../README.md#releases)). Do not put a version into a link, a page or a screenshot.

NativeAOT is not used: it has no JIT and cannot load managed assemblies at run time, so plugin DLLs from the user folder would stop working. Using it would mean compiling every plugin into the exe and replacing reflection-based JSON with source generation.

`Eu5Paths.GameDirectory` (parent of `save games/` and `logs/`) defaults to `<Documents>/Paradox Interactive/Europa Universalis V`. Set `PARADOX_HELPER_EU5_DIR` to an absolute path to override it, with the same rules as `PARADOX_HELPER_DATA_DIR` (tests point the out-of-process MCP server at a temp folder this way).

## Installed game files

`ParadoxHelper.Eu5/Install` is the only code that reads the install, in the App and in the MCP server.

- Location: the folder in **Settings > EU5 install folder** (`pluginSettings.eu5.installPath` in `<DataDirectory>/settings.json`), otherwise the Steam library with app 3450310 (`libraryfolders.vdf`, `appmanifest_3450310.acf`). The setting is read on every call through `PluginSettingsFile`, so the MCP server needs no restart. A wrong folder is an error, never a reason to search elsewhere.
- Parsed files stay in memory until their size or write time changes, so a game update needs no action.
- Map check: the complete location list of the save (`metadata.compatibility.locations`) must equal the order in `definitions.txt`, because save ids are positions in it. A different map, or a save with a mod playset, gives an error instead of a projection.
- Version check: the installed files do not state the game version. `eu5.exe` contains the commit hash that saves record in `metadata.code_version_info`, so the install is the build of the save when the executable contains that hash. Another build with the same map gives a result with a warning.
- Neighbors: saves have no adjacency. `Eu5MapBorders` reads it from the pixels of `locations.png` (colors in `named_locations`) plus the straits in `adjacencies.csv`, about 3 seconds once per process. Canals are ignored because they have to be built.
- Trade: `Eu5TradeRules` reads goods, price limits of the ages, trade costs, trade modifiers, goods of event demand and access rules; names of goods come from `goods_l_english.yml`.
- A plugin declares optional text settings through `IConfigurablePlugin`; Settings shows them before they have a value and removes them when cleared.

World-wide data for such analysis (`Eu5World`: owners and tax of every location, great power points, subjects and levy inputs of every country, treaties, organizations, wars, and the markets, goods, trades and trade routes) comes from the same parse as the snapshot. It is cached as `<key>.world` next to `<key>.json`, because its content is input for analysis and never shown. The snapshot file is written last; a missing or damaged world file is a cache miss.

`Eu5SnapshotService` adds the levy estimate of the player and of every country in `OtherCountries` to each snapshot it loads (`Eu5Levies`, rules from `Eu5GameFiles.GetLevyRules`). The estimate is not cached: it changes with the installed game. Without an install the snapshot carries the reason instead, and everything else works.

`Eu5BestTrades` ranks new trades from `Eu5World.Trade` and the rules of `Eu5GameFiles.GetTradeRules`. The cached trade data is raw and world-wide (markets with supply and demand by kind, merchants, trades of every country), so later economic analysis can reuse it; only the routes between markets are limited to those that touch a market where the player has capacity.

`Eu5BestExportProduction` ranks export production from `Eu5World.Production`, `Eu5World.Trade` and `Eu5GameFiles.GetProductionRules`. Own inputs are goods produced in the building's market after current demand. The new output is exported with the same access, capacity and price rules as a new trade. `Eu5BestImportProduction` covers inputs that need a new import; both use `Eu5ProductionPlanner` for buildings, recipes and profit, and share one trade capacity budget between the routes of an option.

## MCP runtime

`ParadoxHelper.Mcp` runs `paradox-helper` over stdio. Stdout carries MCP messages only; logging goes to stderr. It uses `PluginLoader` with UI loading disabled for `AppPaths.BuiltInPluginsDirectory` and `AppPaths.UserPluginsDirectory`. Each game plugin instance is registered as a singleton under its concrete type. Only `[McpServerToolType]` classes from manifest core assemblies supply tools. A plugin whose tool names collide with the host or an earlier plugin fails to load; the error names the tools and the owner. `get_server_status` reports loaded plugins and all load, discovery or construction failures; failures also go to stderr.

`Eu5Plugin` composes the snapshot service, rakaly and log readers. Snapshot tools resolve the latest save, check the shared disk cache before starting rakaly, extract on a miss and cache only a complete result. Explicit save comparisons accept names from the save folder only, rejecting paths and links. Every snapshot response carries its source name, UTC write time, age in seconds and in-game date. Saves modified during parsing fail with a retry message. Game events are read newest first from the current `game.log`, independently of save freshness.

Tool contracts and examples: [mcp-tools.md](mcp-tools.md).

Agents started in the repository root run `tools/mcp.ps1` (`.mcp.json`, `.codex/config.toml`; keep the command the same in both). It builds the server and the EU5 plugin with their own `--artifacts-path`, then runs a copy in `artifacts/mcp/run/<content hash>/`, so neither a normal build nor the next start touches the files of a running server. The committed configs raise the startup timeout to 600 s for a cold restore and pre-approve the server with all its tools, so the launcher passes `--shipped-plugins-only` (user plugins are not loaded) and a shipped tool that writes must not be added without revisiting the approval.

## Agent integration

The App owns the chat UI. An agent plugin implements `IAgentPlugin` and returns an `IAgentSession`. The Claude plugin runs `claude` in stream-json mode with the ParadoxHelper MCP server and composed skills (shared text + Claude wrapper). The Codex plugin runs `codex app-server`; see [Codex](#codex). The same MCP server and skills can be installed into the user's own agent with **Settings > Install in Claude Code** or **Install in Codex**.

- External install: an agent plugin that also implements `IExternalAgentInstaller` gets an install button in Settings. The App passes its own exe with the `mcp` argument and the skills folder it loaded, so it works from any folder; after moving or renaming the exe the user installs again. The Claude plugin runs `claude mcp add --scope user` and copies the composed skills to `skills/` in the Claude configuration folder (`~/.claude`, or `CLAUDE_CONFIG_DIR`). The Codex plugin runs `codex mcp add` and copies them to `~/.agents/skills`, the user skill folder that Codex documents; other agents that read this folder see the skill too. Both replace an existing `paradox-helper` server entry and refuse to overwrite a skill folder they did not create.
- Answers are shown as formatted Markdown (`MarkView.Avalonia`, `AnswerView`), also while they stream; other chat lines stay plain text. Answer text is untrusted: HTML stays literal, images are never loaded, and only `http`/`https` links open, on a click or Enter.
- Closed `mermaid` fences render asynchronously through `MarkView.Avalonia.Mermaid` and `Mermaider` (both MIT). They are passive images drawn by .NET without a browser, JavaScript, or network requests. Chart source can be copied, and rendering errors and oversized blocks show a note with the original source.
- Chat messages are sent to the agent unchanged. With Claude, a leading `/` therefore runs a skill (`/eu5-advisor`) or a Claude Code command that works without a terminal; this is intended.
- Agent language: **Settings > Agent language** (`agentLanguage` in `settings.json`; absent means Auto; an unknown value fails like other broken settings) offers the languages EU5 ships with. The App passes the English name in `AgentSessionOptions.ResponseLanguage` when it starts a session, so a change applies from the next chat session and messages stay unchanged. The Claude plugin turns it into an `--append-system-prompt` instruction, the Codex plugin adds it to its `developerInstructions`; Auto adds nothing. External installs are not affected.
- Availability: an agent is available when none of its `ConnectionChecks` fails. The App checks all agents at start without blocking the UI, and again on **Check again** (Settings > Agents, or the chat notice). The chat offers only available agents. A remembered agent that is unavailable stays selected and saved; a message sent while its check is pending waits for it.
- Model and effort: an agent plugin may implement `IAgentModelProvider`. The chat then shows both pickers; the choice is saved per agent in `agents` in `settings.json`, passed as `AgentSessionOptions.Model` / `Effort` and applies from the next session. Each session keeps the agent, model and effort it started with. The default passes nothing. A saved value that the agent no longer offers, or that cannot be verified because listing failed, is reported and no session starts. The Claude plugin reads the list from the stream-json `initialize` control response (no model call) and passes `--model` / `--effort`. The Codex plugin reads `model/list` from `codex app-server` (no model call either).
- MCP server name: `paradox-helper` (Claude tool names: `mcp__paradox-helper__<tool>`).
- Skill layout: `skills/shared/<skill>/GUIDE.md` (+ `references/`) holds the agent-independent text; `skills/agents/<agent>/<skill>/SKILL.md` holds the agent's frontmatter and specifics and links `GUIDE.md` relatively.
- Skill composition: the installed skill folder is the shared folder plus the wrapper folder merged into one; a file present in both is an error.
- Claude sessions use the existing Claude Code subscription login. `--setting-sources project` loads only the App-owned workspace (`<DataDirectory>/agents/claude/workspaces/<id>`) so composed `.claude/skills` appear in the session; user-level settings, hooks and plugins stay excluded. Session start fails if the workspace contains anything other than `.claude/skills/` (including the composition manifest `.paradox-helper-skills.json`): for example `CLAUDE.md`, `.claude/CLAUDE.md`, `.claude/settings*.json`, `.claude/rules`, `.claude/agents`, or `.claude/commands`. Parent-directory `CLAUDE.md` files (for example `%USERPROFILE%\CLAUDE.md`) remain an accepted risk: Claude Code may still load them via the project source walk, and this plugin does not scan or block those parents. `--restricted` is not used: it ignores project settings and would hide those skills; built-in tools are already limited with `--tools`. `--allowedTools` pre-approves `mcp__paradox-helper` and `Skill`. `Read`, `Glob` and `Grep` need no rule: Claude Code allows them inside the working directory, and `--permission-mode dontAsk` denies any call that would prompt, including file reads outside it (checked with Claude Code 2.1.358). `--strict-mcp-config` loads only the generated MCP configuration, and `--no-session-persistence` avoids saving chat sessions. Other built-ins are excluded. Authentication and administrator-managed policy remain under Claude Code's control.
- Tests never call a model or start an installed agent. Session tests replay recorded output: `tests/ParadoxHelper.Agents.Claude.Tests/Fixtures`, and `tests/ParadoxHelper.Agents.Codex.Tests/Fixtures` through the `fake-codex` process.

The chat shows the agent pickers and **Start** when there is no saved agent. A successful first start saves the agent choice. Startup and turn failures appear in chat and the diagnostic log.

Each conversation owns its agent process and uses a separate workspace under `<DataDirectory>/agents/<agent>/workspaces/<id>`. New sessions and quick prompts leave other conversations running. The session list lives in memory until the app exits. Stop cancels the active conversation's turn. Messages received outside the visible conversation set its unread indicator and mark the first unseen line with **NEW**.

### Codex

Decision (2026-12-30): Codex is connected directly through `codex app-server` (JSON-RPC over stdio), Claude Code stays on stream-json, and the Agent Client Protocol (ACP) is postponed. Reasons:

- Neither CLI speaks ACP itself. The adapters need Node.js, or add about 78 MiB to a 48.8 MiB release.
- Restrictions are not part of ACP, so each agent would still need its own code. In a test, the Codex adapter silently dropped a misspelled restriction and the shell came back; `codex app-server` refuses to start on an unknown setting.
- Claude through its adapter loses the `dontAsk` permission mode.
- ACP remains an option for agents that support it themselves.

How a session is restricted (`CodexLockdown`, `CodexThread`):

- Restrictions are `-c` overrides at process start: read-only sandbox, no approvals, no shell, web search, subagents, plugins, hooks, apps or memories, and no project instructions. The thread is ephemeral.
- Before the first message the plugin reads the effective settings, features, thread and MCP servers back. Any difference stops the start with an error that names the setting. A `features` table must never be passed to `thread/start`: it replaces the start-up overrides and brings the shell back.
- MCP servers from the user's configuration are disabled for the session. Ours is named `paradox-helper-app` there, so that it cannot merge with the `paradox-helper` entry of an external install.
- Codex starts MCP servers with a filtered environment. Ours gets the App's `PARADOX_HELPER_*` variables through `env_vars`, so it uses the same data and game folders.
- Approval requests and questions from Codex are always refused.
- The session has no file tool, so the shared skill texts are passed as `developerInstructions`.
- The chosen model and effort are `-c` overrides too. Codex accepts any name there, so the plugin checks them against `model/list` first and against the started thread afterwards. The efforts `ultra` (delegates to subagents) and `persistent` (long-running tasks) are not offered.

Codex uses the user's existing login and configuration folder (`~/.codex`, or `CODEX_HOME`). Accepted consequences:

- The global `AGENTS.md` in that folder influences the answers. Codex offers no setting that turns it off.
- The model, the model provider, its endpoint and its credential command come from `config.toml`. The chat and the save data that Codex reads go to that provider.
- `model_instructions_file` is rejected, because it replaces the base instructions of Codex. `notify` programs do not run.

Known risk: Codex has no tool allowlist, so only known tools can be turned off. This was checked with codex-cli 0.180.0. A newer Codex starts without a warning. If it adds a tool, the start checks cannot see it, and the read-only sandbox may not cover it, because hosted tools and apps have separate controls. After a Codex update, compare the tools in a model request with the list for 0.180.0: `exec`, `wait`, `apply_patch` (the sandbox refuses the write), MCP resource helpers, a clock, a question to the user (always refused), and the ParadoxHelper MCP tools.

## Tests

- Unit tests: default; no category.
- `Category=Integration`: real boundaries without machine data: the committed reference save through bundled rakaly, the snapshot service, the MCP server process, committed log fixtures, the release exe alone in an empty folder without an installed .NET (window, plugins, extension, MCP mode, temp cleanup). Runs in CI.
- `Category=Developer`: reads every save in this machine's EU5 save folder, compares its key structure with the reference save (see [eu5-save-format.md](eu5-save-format.md#test-saves)) and extracts a snapshot. Not in CI.

Tests outside `Category=Developer` must not depend on local machine data.

## EU5 plugin UI

`ParadoxHelper.Eu5.Ui` implements `IGameUi` (`GameId` `eu5`). The App calls `CreateMainView` once per game page and `CreateOverlayView` each time overlay settings are applied, with the same `Eu5Plugin` instance. `Eu5GameUi` keeps one `Eu5Session` per plugin: one save watcher, one age timer, one game-running poll, and one minute data-refresh timer; repeated overlay creation does not start another. The session lives until the process exits; `IGameUi` has no dispose hook because plugins are never unloaded while the App runs.

The session loads the latest snapshot off the UI thread at start, on `Eu5SaveWatcher.SaveReady`, on Refresh, and once per minute while EU5 is running. The minute timer stops when the game is not running, and a load already in progress is not overlapped. Melt and extraction failures, and a missing save folder, are shown as errors with no metrics. A failed save watcher is shown as its own error until it delivers a save again. Every data view shows the save name, in-game date and a compact age (`just now`, `12 min ago`, `5 h ago`, `1 d ago`) refreshed on a timer. Connection checks stay on the App Diagnostics page.

Passed goal checks and health rules are struck through. Metrics, goals, health rules and save comparison live in `ParadoxHelper.Eu5/Analysis/` (see [eu5-goals.md](eu5-goals.md)). Goals come from `goals.json` and extensions. The selected goal id is stored in `<DataDirectory>/eu5/ui-state.json`; a corrupt file is reported and is not rewritten until the user picks a goal. Quick prompts call `IGameUiContext.SendToAgentAsync` with `newSession: true`; **Ask the advisor** continues the current conversation and reports a busy-agent error in the EU5 page. The overlay is a compact read-only panel: selected goal checklist, top failed health alerts, data age.

## Settings persistence

Every choice is written when it is made; there is no Save button.

- `<DataDirectory>/settings.json` (`SettingsStore`): agent, model and effort from the chat pickers; language, overlay switch, hotkeys and plugin settings from the Settings page. Each write reads the file again, applies only the changed setting and replaces the file, under a named mutex, so two running apps keep each other's changes. A change that failed to save goes with the next one.
- An invalid value is reported at its field and the stored one is kept. Hotkeys are stored as one set, only while all of them are valid and different.
- An unreadable file disables editing and starts no chat session until it is repaired and reloaded, and is never overwritten.
- `<DataDirectory>/eu5/ui-state.json` (`Eu5UiStateStore`): the selected goal.
- Not stored: window size and position, the open page and tab, overlay visibility and interactive mode, the save diff pair, the event filter and the chat.

## In-game overlay (Windows)

`ParadoxHelper.App/Overlay` hosts a topmost, non-activating Avalonia panel over the game window when the overlay is enabled in settings (off by default). Visibility follows foreground: the configured game process, or the overlay HWND while interactive mode is on. Global hotkeys use `RegisterHotKey`; defaults are `Ctrl+Shift+O` (visibility) and `Ctrl+Shift+I` (interactive / click-through). The Settings page edits those hotkeys by capturing a key combination and edits plugin settings with typed inputs. Passive mode applies `WS_EX_TRANSPARENT` so clicks reach the game; interactive mode removes it so the panel receives input. Win32 interop is gated with `OperatingSystem.IsWindows()`.
