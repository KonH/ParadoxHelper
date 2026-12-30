# ParadoxHelper agent guide

Desktop assistant for Paradox strategy games (EU5 first). Architecture, contracts and ownership: `docs/architecture.md`.

## Commands

- Build: `dotnet build ParadoxHelper.slnx`
- Fetch bundled rakaly (once per clone / after version bump): `powershell -ExecutionPolicy Bypass -File tools/fetch-rakaly.ps1`
- Git LFS: `git lfs pull` (the reference save is stored in LFS)
- Unit tests: `dotnet test ParadoxHelper.slnx --filter "Category!=Integration&Category!=Developer"`
- Integration tests (committed reference save and logs, bundled rakaly, MCP server process, publish): `dotnet test ParadoxHelper.slnx --filter "Category=Integration"`
- Developer tests (real saves in this machine's EU5 save folder, not in CI): `dotnet test ParadoxHelper.slnx --filter "Category=Developer"`

## Conventions

- .NET 10, C# latest, nullable, warnings are errors. Package versions only in `Directory.Packages.props`.
- Code, comments, docs and commit messages in English. Commit messages: one imperative sentence-case line.
- Comments only for non-obvious constraints; public API XML docs where useful.
- Fail loudly: no silent fallbacks, no swallowed exceptions, no partial data presented as complete.
- No game interference: read saves, logs and installed game files only. Never write into the game or user save folders.
- Each behavior gets a test through the real boundary (real files, real subprocess). Mock only paid or networked services (agent model calls).
- Tests outside `Category=Developer` must not depend on local machine data (game saves, game logs, personal paths, installed CLIs beyond `dotnet`). Use committed fixtures in a temp folder.
- Integration tests are marked `[Trait("Category", "Integration")]` and use the committed reference save (`tests/ParadoxHelper.Eu5.Tests/Saves/Fixtures/reference.eu5`, Git LFS) and bundled rakaly; they fail with a clear message when either is missing.
- Developer tests are marked `[Trait("Category", "Developer")]`: they read the real saves (read-only) and compare their structure with the reference save. CI does not run them.
- Contracts in `ParadoxHelper.Core` and `ParadoxHelper.Ui` are shared: change them only when your task says so.
