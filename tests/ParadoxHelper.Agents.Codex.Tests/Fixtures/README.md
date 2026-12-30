# Recorded Codex output

Recorded on 2026-12-30 from `codex app-server` (codex-cli 0.180.0, Windows) and replayed by `ParadoxHelper.Agents.Codex.FakeCli`. User paths and names are replaced.

- `initialize.json`, `config-read.json`, `thread-start.json`, `model-list.json`: `result` of the request with that name.
- `features.json`: all pages of `experimentalFeature/list` joined.
- `mcp-status.json`: the `paradox-helper-app` entry of `mcpServerStatus/list`.
- `turn-events.jsonl`: notifications of one live turn with two MCP calls. Tool results are emptied, only the first six text deltas are kept, and the final text is cut to match them.
