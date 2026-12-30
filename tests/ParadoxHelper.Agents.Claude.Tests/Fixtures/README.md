# Claude Code stream fixture

Recorded with Claude Code 2.1.345, model alias haiku (resolved to claude-haiku-5-5), on 2026-12-27.

One long-lived process received these two user messages:
1. Remember codeword PINE. Reply only PINE.
2. What codeword did I give you? Reply only that word.

Both responses were PINE; each ended with a successful result. Protocol objects retain their original structure, including partial events, assistant snapshots and repeated initialization events. User paths, identifiers and credential expiry are placeholders. Account rate-limit fields and costs use neutral values of the same JSON types. No credential contents are recorded.

The recording used production session arguments and the existing default Claude Code login. User/project/local settings were excluded; initialization lists only built-in plugins.

Offline replay (no model calls):
dotnet test tests/ParadoxHelper.Agents.Claude.Tests

The live recording test and its sanitizer were removed; this fixture is kept as is. Re-recording needs a new opt-in tool and a manual review that the fixture holds no personal data.

## mcp-get-missing.txt

Recorded stderr of `claude mcp get <missing name>` from Claude Code 2.1.345 on 2026-12-28 (exit code 1, empty stdout), terminal color codes included. The server name is replaced with `paradox-helper` and the configured servers with placeholders.
