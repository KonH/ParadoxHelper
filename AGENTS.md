# ParadoxHelper agent guide

Desktop assistant for Paradox strategy games (EU5 first). Architecture, contracts and ownership: `docs/architecture.md`.

## Commands

- Build: `dotnet build ParadoxHelper.slnx`
- Fetch bundled rakaly (once per clone / after version bump): `powershell -ExecutionPolicy Bypass -File tools/fetch-rakaly.ps1`
- Unit tests: `dotnet test ParadoxHelper.slnx --filter "Category!=Integration&Category!=Live"`
- Integration tests (real saves, rakaly, CLIs on this machine): `dotnet test ParadoxHelper.slnx --filter "Category=Integration"`
- Live Claude test (opt-in, two tiny paid Haiku turns using the existing Claude Code login): `dotnet test tests/ParadoxHelper.Agents.Claude.Tests --filter "Category=Live"`

## Conventions

- .NET 10, C# latest, nullable, warnings are errors. Package versions only in `Directory.Packages.props`.
- Code, comments, docs and commit messages in English. Commit messages: one imperative sentence-case line.
- Comments only for non-obvious constraints; public API XML docs where useful.
- Fail loudly: no silent fallbacks, no swallowed exceptions, no partial data presented as complete.
- No game interference: read saves and logs only. Never write into the game or user save folders.
- Each behavior gets a test through the real boundary (real files, real subprocess). Mock only paid or networked services (agent model calls).
- Integration tests are marked `[Trait("Category", "Integration")]` and fail with a clear message when a required local resource is missing.
- Contracts in `ParadoxHelper.Core` and `ParadoxHelper.Ui` are shared: change them only when your task says so.
