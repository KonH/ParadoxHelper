# EU5 goal extensions

An extension is a separate plugin that adds goals to the EU5 goal list, with its own metrics computed from the save snapshot. The app and the EU5 plugin stay as they are: no editing or rebuilding.

Sample: [`samples/Eu5WarChest`](../samples/Eu5WarChest) adds the goal **Build a war chest** and the metric **Months of reserves**.

## Write

A class library with a public class that implements `IEu5GoalExtension` and has a parameterless constructor:

```csharp
public sealed class WarChestGoals : IEu5GoalExtension
{
    public IReadOnlyList<Eu5MetricDefinition> Metrics { get; } = [ /* may be empty */ ];
    public IReadOnlyList<Eu5Goal> Goals { get; } = [ /* at least one */ ];
}
```

| Part | Fields |
|---|---|
| `Eu5MetricDefinition` | `Id`, `Title`, `Read` (value from `Eu5Snapshot`, `null` when the data is missing), optional `Approximate` and `WhyUnavailable` (why `Read` returned `null`) |
| `Eu5Goal` | `Id`, `Title`, `Description`, `Playbook`, `Checks`, optional `Advice` |
| `Eu5Rule` (a check) | `Id`, `Title`, `Metric`, `Comparison`, `Value`, `Tip`; no severity |

- A check uses a built-in metric ([eu5-goals.md](eu5-goals.md#metrics)) or a metric of the same extension.
- `Playbook` names an advisor playbook of the app: a file name in `skills/shared/eu5-advisor/references/` without `.md`.
- `Advice` is added to the prompt that "Ask the advisor" and the quick prompts send for the goal, for both Claude and Codex.
- Goal and metric ids must not clash with built-in ones or with other extensions, so prefix them when in doubt.

`plugin.json` next to the DLL:

```json
{ "id": "eu5-war-chest", "extends": "eu5", "coreAssemblies": ["Eu5WarChest.dll"], "uiAssemblies": [] }
```

`extends` is the id of the extended plugin and `uiAssemblies` stays empty. Do not list or ship `ParadoxHelper.*.dll`: the app provides them. Put other libraries that the extension needs into its folder; a library that the EU5 plugin already has is taken from there.

## Build and install

Requires the .NET 10 SDK. Start ParadoxHelper once: it writes the assemblies to compile against into `%LOCALAPPDATA%\ParadoxHelper\sdk` and keeps them in step with the app. Copy the sample folder from this repository, then build it against that folder, straight into the user plugin folder:

```powershell
dotnet build Eu5WarChest.csproj -c Release -p:ParadoxHelperSdk="$env:LOCALAPPDATA\ParadoxHelper\sdk" -o "$env:LOCALAPPDATA\ParadoxHelper\plugins\eu5-war-chest"
```

With `PARADOX_HELPER_DATA_DIR` set, use `<that folder>\sdk` and `<that folder>\plugins\`. Restart the app; restart the agent too if it uses the installed MCP server. Codex passes only a filtered environment to that server, so a `codex` session outside the app does not see `PARADOX_HELPER_DATA_DIR`. To remove an extension, delete its folder. A selected goal of a removed extension is reported and the choice stays stored until you pick another goal.

Inside this repository `dotnet build` needs no property: the sample references the EU5 project.

## When something is wrong

A broken extension is rejected as a whole and named: `Extension '<id>' of 'eu5': <cause>`. Built-in goals keep working.

| Cause | Where it shows |
|---|---|
| Missing parent, load failure, duplicate goal or metric id, unknown metric or playbook, other invalid data | Red line on the EU5 page, **Diagnostics**, `logs/paradoxhelper.log`, MCP `get_server_status` |
| A metric throws or returns a non-finite number | Error on the EU5 page; checks of that metric are **Unknown** |

Two extensions that claim the same goal or metric id: the first folder by name wins. An extension with the id of another plugin is the one that fails.

## Limits

- Only data already in the snapshot: an extension cannot read more of the save.
- Only the app's playbooks: no plugin skills.
- No version check between the extension and the app. Rebuild the extension after an app update; a mismatch fails when it loads or when a changed member is first used.
- Extension code runs with the full rights of the app, and a metric that never returns blocks the refresh.
- Extension metrics show in goal checks and on the Dashboard, not in Save diff, Health or MCP tools.
