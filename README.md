# C9 CommsClock

Deterministic coaching-call mini-game with explicit state machine, two-process player/crowd booth architecture, resilient local IPC, and offline publishing.

## Project status
F0 Foundation through F4 Two-screen have passed their scoped gates. F5 remains partial: the current integration suite passes 103/103, including the latest persistence tests and local publish/install smoke. The outbound-firewall CI run and human accessibility review remain pending, and a visible/announced countdown is not implemented. The current game still uses legacy League-like scenario vocabulary and has not completed an originality review or the Developer Portal applicability decision; see `docs/implementation-status.md` for current evidence.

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

## Windows booth publish and install
The verified publish profile targets Windows x64 and bundles the .NET runtime into a single executable while shipping the validated fixture/configuration files beside it:

```powershell
dotnet restore C9-CommsClock.csproj --runtime win-x64
dotnet publish C9-CommsClock.csproj --configuration Release --no-restore --nologo -p:PublishProfile=Booth-win-x64
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\install-booth.ps1 -PublishDirectory .\bin\Release\net8.0\win-x64\publish
```

The installer copies the package to the current user's `%LOCALAPPDATA%\Programs\C9CommsClock`, creates its `data` directory, and registers a current-user Start Menu shortcut. Use the `--health` and `--offline --smoke` flags for local diagnostics; see `docs/operations.md` for recovery details and limitations.

## Requirement authority
- `docs/requirements/00-shared-contract.md` — byte-identical v2 shared contract.
- `docs/requirements/project-v2.md` — current project-specific v2 requirements.
- `docs/requirements/project-v1-baseline.md` — preserved v1 details, applicable only where v2 does not supersede them.
- `AGENTS.md` and `.junie/guidelines.md` — mandatory agent rules.

## Accessibility and compliance
Headless accessibility screenshots and the remaining manual operator checklist are in `docs/a11y.md`. The exact legal notice is displayed in the player UI; this does not establish endorsement or resolve the human Developer Portal registration question.

## Gates
Run `make gate` only after the gate targets have been implemented. A scaffold does not pass the gate by default.
