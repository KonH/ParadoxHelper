# Claude Code stream fixture

Recorded with Claude Code 2.1.345, model alias haiku (resolved to claude-haiku-5-5), on 2026-12-27.

One long-lived process received these two user messages:
1. Remember codeword PINE. Reply only PINE.
2. What codeword did I give you? Reply only that word.

Both responses were PINE; each ended with a successful result. Protocol objects retain their original structure, including partial events, assistant snapshots and repeated initialization events. User paths, identifiers and credential expiry are placeholders. Account rate-limit fields and costs use neutral values of the same JSON types. No credential contents are recorded.

The live test uses production session arguments and the existing default Claude Code login. It never calls auth, install or configuration commands. User/project/local settings are excluded; initialization lists only built-in plugins. Administrator-managed policy and built-in customizations remain controlled by Claude Code.

Offline replay:
dotnet test tests/ParadoxHelper.Agents.Claude.Tests --filter "Category!=Live"

Opt-in recording and validation (two paid Haiku turns):
Set PARADOX_HELPER_CLAUDE_FIXTURE_OUTPUT to the desired fixture path, then run:
dotnet test tests/ParadoxHelper.Agents.Claude.Tests --filter "Category=Live"

Inspect the sanitized fixture before committing it.
