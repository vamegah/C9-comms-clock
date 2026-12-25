# C9 CommsClock

Deterministic coaching-call mini-game with explicit state machine, two-process player/crowd booth architecture, resilient local IPC, and offline publishing.

## Project status
This is an updated v2 JetBrains governance and implementation scaffold. It is not a completed application. Do not infer that features, datasets, APIs, tests, packaging, or demos already exist.

## Fixed stack
C# / .NET 8, Avalonia + MVVM, JSON files + SQLite; xUnit, FsCheck, Avalonia.Headless.

## IDE
Rider

## Two-screen local run
Launch the player display and crowd display in separate terminals as separate processes on the same machine and OS user:

```text
dotnet run --project C9-CommsClock.csproj
dotnet run --project C9-CommsClock.csproj -- --crowd
```

Both processes use `C9_IPC_ENDPOINT` as a local named-pipe name. The crowd process reconnects if the player is not available; keys 1–4 submit votes only during the Decision phase. With no votes, the percentage display is `INSUFFICIENT DATA`.

## Requirement authority
- `docs/requirements/00-shared-contract.md` — byte-identical v2 shared contract.
- `docs/requirements/project-v2.md` — current project-specific v2 requirements.
- `docs/requirements/project-v1-baseline.md` — preserved v1 details, applicable only where v2 does not supersede them.
- `AGENTS.md` and `.junie/guidelines.md` — mandatory agent rules.

## First run
1. Open this repository in Rider.
2. Confirm `.junie/guidelines.md` is loaded by Junie and Air.
3. Read `docs/JETBRAINS_FIRST_TASK.md`.
4. Ask the agent for discovery and a requirement-to-test plan only.
5. Review and approve one CORE slice at a time.

## Gates
Run `make gate` only after the gate targets have been implemented. A scaffold does not pass the gate by default.
