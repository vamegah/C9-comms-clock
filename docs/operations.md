# Operations Runbook

## Build, publish, and install

The checked-in profile targets a self-contained Windows x64 single-file executable. From a repository checkout:

```powershell
dotnet restore C9-CommsClock.csproj --runtime win-x64
dotnet publish C9-CommsClock.csproj --configuration Release --no-restore --nologo -p:PublishProfile=Booth-win-x64
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\install-booth.ps1 -PublishDirectory .\bin\Release\net8.0\win-x64\publish
```

The installer operates per-user (no elevation), copies the published tree to `%LOCALAPPDATA%\Programs\C9CommsClock`, creates its `data` directory, and creates `%APPDATA%\Microsoft\Windows\Start Menu\Programs\C9 CommsClock.lnk`. It preserves existing data files when the same package is installed over an existing directory. The default `DataDir` is relative to the installed executable, so runtime files are stored under the installation's `data` directory.

Launch the player with the Start Menu shortcut or `C9-CommsClock.exe`. Launch the separate crowd display from a second process using `C9-CommsClock.exe --crowd`; both use the same local named-pipe endpoint configured by `C9_IPC_ENDPOINT`.

## Health, smoke, and logs

- Run `C9-CommsClock.exe --health` to validate startup readiness and write `data/health.json`; exit `0` is ready/degraded, while the documented failure codes identify invalid configuration or fatal data integrity.
- Run `C9-CommsClock.exe --offline --smoke` for the one-cycle headless smoke check. The package integration test launches the published executable; CI additionally uses a temporary outbound firewall block scoped to that executable and removes the rule in a `finally` block. Local runs do not alter the developer's firewall.
- Structured logs are written to stdout and daily rolling files under `data/logs/commsclock-<date>.log`. They contain no player identity or secret fields.

## Session recovery and operator controls

- The player holds `data/session.lock` with its PID and process-start timestamp. Startup leaves a live owner alone; an abandoned lock is archived/recovered to Idle. A valid prior `data/session.json` is archived as `session.recovered.<UTC timestamp>.json` without pruning older archives.
- Session recovery uses its approved outer `IOException` HRESULT `0x80070020` retry with finite 100/200/400/800/1600 ms delays. Its call to `AtomicFileWriter` disables inner retries so the schedule is not stacked.
- Other `AtomicFileWriter` call sites use the same finite retry schedule only for `0x80070020` during temp-to-target rename and temporary-file cleanup. Other HRESULTs fail immediately; after exhaustion it reports `C9-STORAGE-001` and preserves the previous target.
- In kiosk mode, `Ctrl+Alt+Shift+Q` exits. Press `R` to arm reset; `Ctrl+Alt+Shift+R` confirms, and any other key cancels the inline prompt. Confirmed reset returns to Idle, keeps the current fixture entry, and clears all aggregate leaderboard counters. Input activity resets the configured idle timer.
- If a JSON write fails, the UI shows `C9-STORAGE-001` or `C9-IO-001` as appropriate; the atomic writer does not publish a partial replacement. A malformed leaderboard is refused rather than silently replaced.

## Persistent state and limits

`data/leaderboard.json` uses schema version `1.0.0`, `offline: true`, aggregate session/player/crowd win totals, and an ISO UTC `updated_at`. The store uses a cross-process file lock and atomic replacement; it waits at most 5 seconds in 10 ms intervals for an exclusive lock, then reports `C9-IO-001` without overwriting concurrent state. It stores no user identities, per-player performance, ranked order, or skill rating.

Backup/restore and a recovery-point objective are not implemented in this CORE slice (EXT FR-19/NFR-20 remain deferred). No online service, GRID, Riot API, or credential is required. The current game originality review, Developer Portal applicability decision, manual screen-reader walkthrough, and visible/announced countdown remain open; this runbook is not a release or compliance certification.
