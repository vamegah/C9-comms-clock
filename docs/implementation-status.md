# Implementation Status

**Overall status: IN PROGRESS — F0 Foundation, F1 Outcome engine, F2 FSM & lifecycle, F3's scoped FR-2/FR-11/FR-15 requirements (including the exact Riot legal notice), and F4's approved FR-12/13 scope have passed.** Added Phase 6 crowd-result displays remain outstanding, and this status does not claim full project compliance.

## CORE phase sequence

The sequence below follows `docs/requirements/03-commsclock.md` §15. F3 added the desktop UI and F4 added only the approved local IPC; no HTTP endpoint, persistence, or later-phase behavior was added.

| Phase | CORE scope from the build order | Status |
|---|---|---|
| F0 — Foundation | FR-1, FR-1A, FR-3, FR-4, FR-9 (validation only), fixture generator and realism tests. | **PASS** — build, tests, health, smoke, fixture verification and format gates passed; exact evidence below. |
| F1 — Outcome engine | FR-8 and FR-10 runtime parity; FsCheck properties and C# parity. | **PASS** — deterministic scorer, fixture parity, 100% line coverage for each `src/core` class, and regression tests passed. |
| F2 — FSM & lifecycle | FR-5, FR-6 and FR-7. | **PASS** — the approved sharing-violation retry and recovery tests passed; the full current integration suite passed 73/73 on rerun. |
| F3 — UI | FR-2, FR-11 and FR-15. | **PASS for scoped requirements** — the exact Riot legal notice is now present in the player’s fixed About / Legal area and verified by headless UI tests; broader accessibility/originality concerns remain outside this scoped phase gate. |
| F4 — Two-screen | FR-12 and FR-13 [CORE]; FR-14 [EXT] deferred. | **PASS for approved FR-12/13 scope** — all planned tests and quality checks passed. The added player-choice, crowd-leader, and final-result/explanation displays from the newer brief remain explicitly outstanding and are not claimed complete. |
| F5 — Persistence & packaging | FR-16–FR-23 as scoped in §15. | Not started. |

F5 and later CORE phases, and all EXT work, remain unstarted.

## Foundation and F1 requirement traceability

F0 scope is explicit in `docs/requirements/03-commsclock.md` §15. F1 adds the approved FR-8 scorer and FR-10 fixture parity; F2–F4 implementation/evidence is listed in the remaining traceability table, while F5 and later remain out of scope.

| Requirement ID | Requirement and acceptance | Implementation and test evidence | Status |
|---|---|---|---|
| NFR-1 [CORE] | Layered configuration; startup validation and field-level errors. | `src/Program.cs`, `src/Configuration/AppOptions.cs`, `src/appsettings.json`; `tests/integration/HostConfigurationTests.cs` covers file/env/CLI precedence and validation. | **PARTIAL** — the approved task-specific FR-1 configuration contract passes; broader shared-contract precedence remains a documented conflict. |
| NFR-2 [CORE] | Secrets hygiene and scanner. | `.env.example` has exactly the six approved non-secret keys; no secrets are configured or required. | **PARTIAL** — no gitleaks CI gate was implemented or run in F0. |
| NFR-3 [CORE] | Structured JSON stdout and rotating-file logs with shared-contract fields. | `src/service/StructuredLogging.cs`; required FR-3 fields validated in `tests/integration/HostConfigurationTests.cs`. | **PARTIAL** — F0 FR-3 fields pass; the broader shared NFR-3 field set is not claimed complete. |
| NFR-5 [CORE] | Typed errors mapped to stable codes/statuses; API errors use the required envelope where an API applies. | `src/core/Errors.cs`, `src/Data/FoundationException.cs`, `src/Program.cs`, `src/Data/DatasetLoader.cs`; unit and integration tests cover the taxonomy and Foundation error codes. | **PARTIAL** — the approved Foundation boundary codes are mapped; the broader error contract and any applicable API envelope remain incomplete. |
| NFR-6 [CORE] | Dataset ID/schema/checksum/row-count/synthetic/created-at validation and refusal of corrupt data. | `src/Data/DatasetLoader.cs`, `data/fixtures/manifest.json`, `data/fixtures/states.json`; negative integrity tests in `FoundationReadinessTests.cs`. | **PASS for the approved synthetic fixture contract** — broader dataset intake is not claimed. |
| NFR-7 [CORE] | Idempotent versioned migrations and downgrade documentation. | `src/Data/Migrations/0001_init.sql`, `src/Data/MigrationRunner.cs`; idempotence in `FoundationReadinessTests.cs`. | **PARTIAL** — the F0 migration gate passes; downgrade procedure is not documented in this slice. |
| FR-1 [CORE] | Generic host, DI, validated config and `--health` shell. | `src/Program.cs`, `src/Configuration/AppOptions.cs`, `src/appsettings.json`; `HostConfigurationTests.cs`. | **PASS** — build, `ValidateOnStart`, config precedence and invalid-config behavior verified. |
| FR-1A [CORE] | Manifest/checksum/schema/model/baseline loading and dataset-load audit. | `src/Data/DatasetLoader.cs`, `src/Data/AuditWriter.cs`, `src/Data/MigrationRunner.cs`, `src/Data/Migrations/0001_init.sql`; `FoundationReadinessTests.cs`. | **PASS** — checksum/schema/model/baseline failures, missing-model degradation, migrations and audit chain tested. |
| FR-3 [CORE] | Serilog JSON stdout and rotating file logs with `ts`, `level`, `event`, `session_id`, `state`, `code_version`. | `src/service/StructuredLogging.cs`; stdout and file field assertions in `HostConfigurationTests.cs`. | **PASS** |
| FR-4 [CORE] | Full readiness file and one-cycle headless smoke; `--offline` is a no-op. | `src/Program.cs`, `src/service/HealthReport.cs`; readiness, smoke and offline tests. | **PASS** — after F1, `outcome_engine` reports `pass`; ready/degraded/unready behavior remains tested. |
| FR-9 [CORE] | Validation-only `source="design"` and non-empty `rationale` contract. | `src/Data/DatasetLoader.cs`, `data/calls.json`, `data/parameters.json`; valid and invalid metadata tests. | **PASS** — invalid calls and parameter metadata return `C9-MODEL-002`. |
| Fixture generator | Deterministic approved synthetic fixture and realism contract. | `scripts/generate_fixture.py`, `requirements-fixture.txt`, `data/{calls,parameters}.json`, `data/fixtures/`; `tests/integration/test_fixture_realism.py`. | **PASS** — byte verification, realism and 100-run formula hash checks passed. |
| FR-10 [CORE] | Precompute baseline offline; runtime parity is tested by FR-8. | `scripts/generate_fixture.py` writes stored scores/baselines; `src/Data/DatasetLoader.cs` validates their presence and exposes validated model values; `tests/property/FixtureParityTests.cs` compares every score and stored baseline. | **PASS for the approved synthetic fixture** — all 120 states match the C# scorer within `1e-9`; baseline parity is test-only and no runtime baseline recomputation was added. |

## CORE requirement traceability — remaining requirements

`BLOCKED — later phase` means no implementation/test evidence is recorded and the phase is gated on Foundation; it is not a claim that the requirement itself is ambiguous. Requirement names follow the IDs and titles in the shared contract and CommsClock v2 requirements.

| Requirement ID | Requirement | Implementation / test evidence | Status |
|---|---|---|---|
| NFR-4 [CORE] | Health & metrics | `--health` emits the approved full Foundation readiness file and tests exercise ready, degraded and unready states. | **PARTIAL** — Foundation readiness is implemented; the broader category-3 metrics requirement is not. |
| NFR-8 [CORE] | Performance budgets | `tests/integration/FsmLifecycleTests.cs` checks average state-transition time and the configured round timer sum. | **PARTIAL** — the measured transition average and 58-second configured timer total meet their scoped assertions; end-to-end round and cold-start budgets are not fully measured. |
| NFR-9 [CORE] | Determinism | `src/core/OutcomeEngine.cs`; 100 repeated score hashes and FsCheck idempotence in `tests/property/OutcomeEngineProperties.cs`. | **PASS for the implemented core computation** — the outcome score is pure and produced an identical hash across 100 runs. |
| NFR-10 [CORE] | Security baseline | No boundary/path-guard implementation or CI analyzer evidence recorded. | **BLOCKED — later phase** |
| NFR-11 [CORE] | Accessibility | `locales/en.json`, `src/ui/MainWindow.axaml`, `src/ui/CrowdWindow.axaml`, `docs/a11y.md`; headless tests verify the exact legal notice, existing Reveal disclaimer and crowd labels. | **PARTIAL** — legal-notice keyboard focus and automation name are tested; full keyboard/focus review, high contrast, text scaling, manual screen-reader walkthrough and checklist evidence remain incomplete. |
| NFR-13 [CORE] | Packaging & offline | No self-contained publish or offline smoke evidence; installer status is not validated here. | **BLOCKED — later phase** |
| NFR-14 [CORE] | Artifact provenance | No artifact writer or complete provenance/golden test evidence. | **BLOCKED — later phase** |
| NFR-15 [CORE] | Test pyramid | `tests/unit/`, `tests/integration/`, and `tests/property/`; the F2 filtered Cobertura report again shows 100% line coverage for each class sourced from `src/core`. | **PARTIAL** — core coverage exceeds 80%; the full unit/integration/contract/golden/property pyramid remains incomplete. |
| NFR-16 [CORE] | Static analysis & typing | Prior FR-1 format verification was reported; no current phase-wide CI/analyzer evidence. | **BLOCKED — later phase** |
| NFR-17 [CORE] | CI pipeline | Existing workflows are scaffolds; no complete pipeline execution evidence. | **BLOCKED — later phase** |
| NFR-18 [CORE] | Documentation set | ADR-0004 is accepted; the remaining ADRs are proposed and the full required documentation/evidence set is incomplete. | **BLOCKED — later phase** |
| NFR-19 [CORE] | Audit trail | `src/Data/AuditWriter.cs` appends dataset-load events with a tested hash chain. | **PARTIAL** — only the F0 dataset-load event is implemented; session/export audit coverage and audit verification remain out of scope. |
| NFR-21 [CORE] | Graceful degradation | `src/ui/PlayerViewModel.cs` disables round start when the model is unavailable; `PlayerUiTests.MissingDesignModelDisablesRoundStart`; Foundation integrity/readiness tests remain in place. | **PARTIAL** — degraded UI behavior is now verified; the broader NFR-21 readiness/error presentation remains incomplete. |
| NFR-22 [CORE] | Dependency hygiene | `DEPENDENCIES.md` records F3 direct/transitive versions and licenses; final 2026-12-24 NuGet/Python audits are recorded. | **PARTIAL** — the requirements’ Serilog license discrepancy remains unresolved, `Avalonia.BuildServices` has no NuGet license expression (build-only), and complete generated third-party notices are still missing. |
| NFR-24 [CORE] | Human-in-the-loop for AI | No applicability decision or AI governance implementation/test evidence recorded. | **BLOCKED — later phase** |
| FR-2 [CORE] | MVVM | `src/ui/App.axaml`, `App.axaml.cs`, `MainWindow.axaml`, `MainWindow.axaml.cs`, `PlayerViewModel.cs`; independent VM and Avalonia headless checks in `tests/integration/PlayerUiTests.cs`. | **PASS** — the host launches a logic-free Avalonia view backed by a CommunityToolkit MVVM view model; view-model and headless UI tests pass. |
| FR-5 [CORE] | Explicit FSM | `src/core/RoundStateMachine.cs`, `src/core/Errors.cs`, `src/service/RoundController.cs`; transition/error cases in `tests/integration/FsmLifecycleTests.cs`. | **PASS for F2** — all legal/illegal edges and Reset confirmation guard are tested; the controller logs `C9-STATE-001`, recovers to Idle, and does not propagate the error. |
| FR-6 [CORE] | Timers & cancellation | `src/service/IRoundTimer.cs`, `src/service/RoundController.cs`; early lock, shutdown, full-cycle timing, and no-untokened-delay checks in `FsmLifecycleTests.cs`. | **PASS for F2** — 5/45/8-second phases use cancellation tokens; early lock cancels the decision timer and shutdown leaves the controller Idle. |
| FR-7 [CORE] | Crash recovery | `src/Data/SessionRecovery.cs`, `src/Data/SessionFileRetry.cs`, `src/Program.cs`, `src/service/StructuredLogging.cs`; recovery and exact-HRESULT retry tests in `FsmLifecycleTests.cs` and `SessionFileRetryTests.cs`. | **PASS for F2** — dead owner detection, timestamped session archive, Idle initialization, `RECOVERED` / `C9-STATE-002`, and bounded retries only for sharing-violation `IOException` are verified. |
| FR-8 [CORE] | Deterministic engine | `src/core/OutcomeEngine.cs`, `RoundState.cs`, `OutcomeParameters.cs`; `src/Data/DatasetLoader.cs`; `tests/property/OutcomeEngineProperties.cs` and `FixtureParityTests.cs`. | **PASS** — FsCheck properties cover idempotence, risk monotonicity, gold-swing sign symmetry and bounds; a 100-run hash test and all-fixture parity pass. |
| FR-11 [CORE] | Mandatory disclaimer | `locales/en.json`, `src/ui/EnglishStrings.cs`, `src/ui/PlayerViewModel.cs`, `src/ui/MainWindow.axaml`; `PlayerUiTests.RevealViewShowsUnclosableDisclaimerAtFourteenPointsOrLarger` and `PlayerUiTests.RiotLegalNoticeIsExactReadableAccessibleAndPersistent`. | **PASS for the scoped notice requirement** — the separate Reveal design-model disclaimer remains; the exact Riot notice is visible in the fixed About / Legal area at 19 DIP, keyboard-focusable, named for assistive technology, and tested in every round phase. This is not a claim of Riot approval or overall compliance. |
| FR-12 [CORE] | Process split | `src/Program.cs` (`--crowd`), `src/adapter/NamedPipePlayerServer.cs`, `src/adapter/NamedPipeCrowdClient.cs`, `src/service/IpcEnvelope.cs`, `src/service/PlayerCrowdCoordinator.cs`, `src/ui/CrowdViewModel.cs`, `src/ui/CrowdWindow.axaml`; `IpcEnvelopeTests`, `TwoProcessIpcTests.CrowdPeerProcessReceivesStateAndSendsVote`, and `CrowdUiTests`. | **PASS for approved protocol** — current-tree F4 tests pass 16/16 and the full integration suite passes 73/73; crowd state carries phase, validated fixture, `dataset_id`, `n`, and `synthetic`. Added player-choice/result displays remain outstanding. |
| FR-13 [CORE] | Resilient IPC | `src/adapter/NamedPipeCrowdClient.cs`, `src/adapter/NamedPipePlayerServer.cs`, `src/service/PlayerCrowdCoordinator.cs`; `NamedPipeIpcTests.CrowdClientReconnectsAndReceivesLatestStateAfterPipeDrop`, `NamedPipeIpcTests.PlayerContinuesWithZeroVotesWhenCrowdDisconnectsAndReconnects`, and `PlayerCrowdCoordinatorTests`. | **PASS for approved reconnect contract** — current-tree disconnect/reconnect tests pass; retry is indefinite from 250 ms to a 5-second cap, and absent/disconnected crowd state yields zero votes with `INSUFFICIENT DATA` percentages. |
| FR-15 [CORE] | Kiosk hardening | `src/Program.cs`, `src/ui/PlayerViewModel.cs`, `src/ui/MainWindow.axaml.cs`, `src/service/RoundController.cs`; bare-switch, staff-chord, inactivity, reset, timeout and fixture-order tests in `PlayerUiTests.cs`. | **PASS** — `--kiosk` blocks ordinary close, staff chords gate exit/reset, activity timeout returns to Idle, and confirmed reset preserves the fixture entry. |
| FR-16 [CORE] | Atomic writes | No atomic file writer or interruption test. | **BLOCKED — later phase** |
| FR-17 [CORE] | Leaderboard v2 | No leaderboard implementation or concurrency/schema tests. | **BLOCKED — later phase** |
| FR-20 [CORE] | Original-asset lint | No prohibited-mark lint execution/test evidence. | **BLOCKED — later phase** |
| FR-21 [CORE] | Accessibility | `src/ui/MainWindow.axaml`, `src/ui/CrowdWindow.axaml`, `tests/integration/PlayerUiTests.cs`, `tests/integration/CrowdUiTests.cs`, and `docs/a11y.md` cover selected keyboard paths, the exact legal notice, Reveal disclaimer, and crowd labels. | **PARTIAL** — full keyboard/focus coverage, high contrast, text scaling, manual screen-reader walkthrough, screenshots, and a signed checklist remain incomplete. |
| FR-22 [CORE] | Offline publish | No self-contained packaged artifact or networking-disabled smoke test. | **BLOCKED — later phase** |

EXT requirements are not part of this CORE traceability table and remain unstarted.

## Phase limitations and documented discrepancies

- The approved synthetic fixture, model constants, formula, schema, manifest checksum convention, config path bootstrap, audit serialization, and SQLite DDL were used as specified; no further F0 decision was needed.
- The shared-contract configuration/logging details remain broader than this prompt’s approved FR-1/FR-3 fields; the corresponding NFRs are not claimed complete.
- `DEPENDENCIES.md` records publisher metadata for the Serilog packages as Apache-2.0, while `docs/requirements/03-commsclock.md` §11 lists MIT. This discrepancy is preserved for review rather than silently changing the requirements or misreporting licenses.
- F2 used the user-delegated recommendation: the ordinary cycle is `Idle → ShowState → Decision → Reveal → Idle`; a confirmed Reset request from any non-Reset state enters Reset and Reset returns to Idle.
- F2 lock records store owner PID and UTC process-start time; stale `data/session.lock` triggers archive of an existing `data/session.json` to `session.recovered.<UTC timestamp>.json`, then starts in Idle. The live-owner case is left untouched; no separate single-instance rejection behavior is claimed.
- F3 interaction decisions were approved: Idle has a Start Round control; fixture entries cycle in array order; confirmed reset retains the current entry; an unselected timeout reveals `NO CALL SELECTED` without scoring; keyboard/pointer activity resets `C9_SESSION_IDLE_SEC`; kiosk exit/reset chords are `Ctrl+Alt+Shift+Q` and `R` followed by `Ctrl+Alt+Shift+R`.
- F3 uses Avalonia/Desktop/Fluent/Headless 11.1.5, CommunityToolkit.Mvvm 8.3.2, and the approved `Tmds.DBus.Protocol` 0.21.3 override; package licenses and final vulnerability results are documented. NFR-22 remains partial because full generated upstream third-party notices are not yet present.
- The normal desktop window was not launched interactively in this noninteractive environment; Avalonia headless UI tests, plus direct `--health` and `--smoke`, provide the recorded execution evidence.
- F4’s approved architecture is recorded in `docs/adr/0004-named-pipe-two-screen-ipc.md`: same executable with `--crowd`, player-hosted named pipe, version-1 newline-delimited JSON, dataset provenance on state snapshots, 250 ms–5 s capped exponential retries, and `INSUFFICIENT DATA` for zero-vote percentages. FR-14’s explicit mismatch message remains deferred as EXT. The owner directed F4 to remain limited to FR-12/13; the newer product brief's player-choice, crowd-leader, and final-result/explanation displays remain outstanding and are not claimed complete.
- `.gitattributes` preserves LF for checksum-covered JSON and `scripts/generate_fixture.py`; fixture verification passed on the Windows checkout. Runtime tests were executed on Windows only; Linux/macOS named-pipe behavior was checked against the official .NET documentation but not executed here.
- After the F4 report, FR-11 was reopened and the exact Riot legal notice was implemented and tested before any later phase, as directed by the owner. F5 — Persistence & packaging was not started.

## Verification record

### F0 Foundation (historical)

- `dotnet build C9-CommsClock.csproj --nologo` — passed; 0 warnings, 0 errors.
- `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --nologo` — 23 passed, 0 failed, 0 skipped.
- `dotnet run --project tests\unit\C9-CommsClock.UnitTests.csproj` — passed; error taxonomy harness completed.
- `python -m unittest discover -s tests\integration -p test_fixture_realism.py` — 4 passed.
- `python scripts\generate_fixture.py --seed 20260101 --project commsclock --out data\fixtures\ --verify` — passed; byte-for-byte fixture verification succeeded.
- `dotnet bin\Debug\net8.0\C9-CommsClock.dll --health` — exit 0; `data/health.json` reported `ready`, with seven checks passing and only `outcome_engine` `not_configured`.
- `dotnet bin\Debug\net8.0\C9-CommsClock.dll --offline --smoke` — exit 0; emitted the five-state headless cycle and `SMOKE_COMPLETE`.
- `dotnet format C9-CommsClock.csproj --verify-no-changes --no-restore`, the integration-project equivalent, and the unit-project equivalent — all passed.
- Runtime and test `dotnet list package --vulnerable --include-transitive` scans — no vulnerable packages; `python -m pip_audit --requirement requirements-fixture.txt` — no known vulnerabilities, all dated 2026-12-24 UTC.
- `python scripts\check_enterprise.py` — exit 0; structural scaffold check only, not a runtime-completion claim.
- `python scripts\check_provenance.py` — exit 1 because the repository script explicitly reports that the artifact-provenance checker is unimplemented; NFR-14 artifact verification is outside F0.
- `make test`, `make lint`, `make typecheck`, and `make build` could not run because GNU Make is unavailable. The Makefile has placeholder `test`/`lint`/`type` rules and no `typecheck` or `build` targets; the applicable .NET build, test, and format equivalents above were run.
- `git diff --check` reports a trailing blank line at EOF in `docs/requirements/03-commsclock.md`; that requirements document was left unchanged.

### F1 Outcome engine

- `dotnet build C9-CommsClock.csproj --no-restore --nologo` — passed; 0 warnings, 0 errors.
- `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --no-restore --nologo` — 32 passed, 0 failed, 0 skipped.
- `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --no-restore --nologo --filter FullyQualifiedName~C9CommsClock.Tests.Property --collect:"Code Coverage;Format=Cobertura"` — 9 passed; Cobertura reports 100% line coverage for each class in `src/core`.
- A full-suite coverage-collector attempt exited 1 because 14 `AppProcess.Dispose()` cleanups received `UnauthorizedAccessException` deleting copied `e_sqlite3.dll`; no assertion failure was reported. The full suite passes without the collector, and isolated core coverage passes.
- `dotnet run --project tests\unit\C9-CommsClock.UnitTests.csproj --no-restore` — passed; error taxonomy harness completed.
- `dotnet format C9-CommsClock.csproj --verify-no-changes --no-restore`, the integration-project equivalent, and the unit-project equivalent — all passed.
- `python scripts\generate_fixture.py --seed 20260101 --project commsclock --out data\fixtures\ --verify` — passed; `python -m unittest discover -s tests\integration -p test_fixture_realism.py` — 4 passed.
- Runtime and integration `dotnet list package --vulnerable --include-transitive` scans — no vulnerable packages; `python scripts\check_enterprise.py --root . --out out` — exit 0, structural scaffold check only.
- `check_provenance.py` was not run for F1: artifact export/provenance is outside this phase. Make targets remain unavailable because GNU Make is not installed; corresponding .NET build/test/format checks ran.

### F2 FSM & lifecycle

- `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --no-restore --nologo --filter FullyQualifiedName~FsmLifecycleTests` — 12 passed, 0 failed, 0 skipped.
- `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --no-restore --nologo` — 44 passed, 0 failed, 0 skipped.
- `dotnet build C9-CommsClock.csproj --no-restore --nologo` — passed; 0 warnings, 0 errors.
- `dotnet run --project tests\unit\C9-CommsClock.UnitTests.csproj --no-restore` — passed; error taxonomy harness completed.
- `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --no-restore --nologo --filter "FullyQualifiedName~C9CommsClock.Tests.Property|FullyQualifiedName~FsmLifecycleTests&FullyQualifiedName!~ApplicationStartupRecoversStaleSessionLock" --collect:"Code Coverage;Format=Cobertura"` — 20 passed; F2 core classes report 100% line coverage, with F1 core property/parity coverage included.
- `dotnet format C9-CommsClock.csproj --verify-no-changes --no-restore`, the integration-project equivalent, and the unit-project equivalent — all passed.
- `python scripts\generate_fixture.py --seed 20260101 --project commsclock --out data\fixtures\ --verify` — passed; `python -m unittest discover -s tests\integration -p test_fixture_realism.py` — 4 passed.
- Runtime and integration `dotnet list package --vulnerable --include-transitive` scans — no vulnerable packages from the current NuGet source. No package was added for F2.
- `python scripts\check_enterprise.py --root . --out out` — exit 0; output remains a scaffold-structure result and says runtime/API/provenance/audit checks still require implementation. `check_provenance.py` was not run because F2 adds no artifact exports; Make targets were not run because GNU Make is unavailable, with .NET build/test/format equivalents executed.
- The approved `SessionFileRetry` correction retries only `IOException` with HRESULT `0x80070020`, with 100/200/400/800/1600 ms delays and the original failure propagated after exhaustion. The focused retry/recovery tests passed 15/15. The first full run had 72 passes and one `AppProcess.Dispose()` cleanup failure deleting a copied `e_sqlite3.dll`; that test passed alone and the rerun passed 73/73. Active-owner locks remain unchanged; this phase does not implement a single-instance rejection contract. `session.json` is initialized to Idle at startup and rotated on stale recovery; no UI session-state persistence is claimed.
- `dotnet build C9-CommsClock.csproj --no-restore --nologo` passed with 0 warnings/errors; the unit error-taxonomy harness passed. App, integration, and unit `dotnet format --verify-no-changes --no-restore` checks passed. Fixture `--verify`, the four Python realism tests, and `python scripts\check_enterprise.py` passed; the enterprise checker reported structural scaffolding only. No package was added for this correction.

### F3 UI

- `dotnet build C9-CommsClock.csproj --no-restore --nologo` — passed; 0 warnings, 0 errors.
- `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --no-restore --nologo` — 54 passed, 0 failed, 0 skipped.
- `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --no-restore --nologo --filter FullyQualifiedName~PlayerUiTests --collect:"Code Coverage;Format=Cobertura"` — 10 passed; Cobertura report generated at `tests/integration/TestResults/1bf5b70e-e5e9-4df1-b5c5-a1af1470d69f/makvi_DESKTOP-UGOB8EB_2026-12-24.10_19_55.cobertura.xml`.
- `dotnet run --project tests\unit\C9-CommsClock.UnitTests.csproj --no-restore` — passed; error taxonomy tests passed.
- `dotnet format C9-CommsClock.csproj --verify-no-changes --no-restore` and the integration/unit project equivalents — all passed.
- `python scripts\generate_fixture.py --seed 20260101 --project commsclock --out data\fixtures\ --verify` — passed; `python -m unittest discover -s tests\integration -p test_fixture_realism.py` — 4 passed.
- Runtime and integration `dotnet list package --vulnerable --include-transitive` scans — no vulnerable packages on 2026-12-24 after the approved `Tmds.DBus.Protocol` 0.21.3 override. `python scripts\check_enterprise.py --root . --out out` — exit 0; structural scaffold check only, with runtime/API/provenance/audit checks still reported as incomplete.
- `check_provenance.py` was not run because F3 adds no exported artifacts. GNU Make targets were not run; GNU Make is unavailable, and the .NET build/test/format equivalents were executed. The normal desktop window was not started interactively; the view and kiosk close behavior were tested headlessly.
- Two earlier full-suite attempts each had one unexplained exit-4 mismatch: `HealthRejectsInvalidDesignMetadata` (expected 1) and `ConfigurationEnvironmentOverridesFileAndUnprefixedValueIsIgnored` (expected 0). Both passed in isolation, the environment-precedence test passed on the next full run, and the final full suite passed 54/54; expected assertions remain unchanged, and failure-only diagnostics now include child stdout/stderr. Neither cause was reproduced.
- No unresolved F3 test/build/format/security-audit failure remains. NFR-22 generated third-party notice acceptance remains incomplete outside the scoped FR-2/FR-11/FR-15 gate.
- FR-11 correction (2026-12-25): `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --no-restore --nologo --filter FullyQualifiedName~PlayerUiTests` — 11 passed; full integration regression — 74 passed, 0 failed, 0 skipped. The focused test asserts the exact legal wording, 19-DIP font, keyboard focusability, automation name, and visibility in Idle/ShowState/Decision/Reveal.
- `dotnet restore C9-CommsClock.csproj --nologo` and integration-project restore — passed; the IPC peer was up to date. `dotnet build C9-CommsClock.csproj --no-restore --nologo` — passed, 0 warnings/errors.
- `dotnet format --verify-no-changes --no-restore` for app, integration, unit, and IPC-peer projects — all passed. `dotnet run --project tests\unit\C9-CommsClock.UnitTests.csproj --no-restore` — passed.
- Fixture generator `--verify` passed; `python tests\integration\test_fixture_realism.py` — 4 passed. Vulnerability audits for app, integration, unit, and IPC-peer projects found no vulnerable packages using the current NuGet source.
- `python scripts\check_enterprise.py` — exit 0, structural scaffold check only. `check_provenance.py` was not applicable because this correction adds no exported artifact; GNU Make targets were not run because GNU Make is unavailable. No runtime package was added.

### F4 Two-screen

- `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --no-restore --nologo --filter FullyQualifiedName~IpcEnvelopeTests|FullyQualifiedName~NamedPipeIpcTests|FullyQualifiedName~PlayerCrowdCoordinatorTests|FullyQualifiedName~CrowdUiTests|FullyQualifiedName~TwoProcessIpcTests` — current-tree F4 suite: 16 passed, 0 failed, 0 skipped.
- `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --no-restore --nologo` — current-tree full integration suite: 73 passed, 0 failed, 0 skipped on rerun; FR-7 focused recovery/retry tests passed 15/15. The first run's single `AppProcess.Dispose()` cleanup failure and its isolated pass are recorded under F2 above.
- `dotnet test tests\integration\C9-CommsClock.IntegrationTests.csproj --no-restore --nologo --filter "FullyQualifiedName~C9CommsClock.Tests.Property|FullyQualifiedName~FsmLifecycleTests&FullyQualifiedName!~ApplicationStartupRecoversStaleSessionLock" --collect:"Code Coverage;Format=Cobertura"` — 20 passed; `tests/integration/TestResults/65d1b851-8217-4089-9c8b-98851182afa8/makvi_DESKTOP-UGOB8EB_2026-12-25.11_44_18.cobertura.xml` shows 100% line coverage for each `src/core` class.
- `dotnet build C9-CommsClock.csproj --no-restore --nologo` — passed with 0 warnings/errors. `dotnet run --project tests\unit\C9-CommsClock.UnitTests.csproj --no-restore` — passed. `dotnet format` verification with `--verify-no-changes --no-restore` passed for app, integration, unit, and IPC-peer projects.
- `python scripts\generate_fixture.py --seed 20260101 --project commsclock --out data\fixtures\ --verify` — passed; `python tests\integration\test_fixture_realism.py` — 4 passed; `python -m pip_audit --requirement requirements-fixture.txt` — no known vulnerabilities.
- `dotnet list C9-CommsClock.csproj package --vulnerable --include-transitive` and the integration-project equivalent — no vulnerable packages. `python scripts\check_enterprise.py` — exit 0, structural scaffold check only. Make targets were not run because GNU Make is unavailable; `check_provenance.py` is not applicable because F4 exports no artifacts.
- `dotnet bin\Debug\net8.0\C9-CommsClock.dll --health` — exit 0; `bin\Debug\net8.0\data\health.json` reported `ready` with all eight checks passing. `dotnet bin\Debug\net8.0\C9-CommsClock.dll --offline --smoke` — exit 0; the expected Idle/ShowState/Decision/Reveal/Idle cycle completed.
- No runtime package was added. The desktop crowd window was headless-tested; it was not launched interactively. FR-14 remains deferred as EXT.

**Acceptance decision: F0 Foundation PASS; F1 Outcome engine PASS; F2 FSM & lifecycle PASS; F3 PASS for scoped FR-2/FR-11/FR-15 including the exact mandatory legal notice; F4 PASS for the approved FR-12/13 scope.** The additional Phase 6 crowd displays, complete accessibility work, original-game redesign, and Developer Portal decision remain outstanding; full product/legal compliance is not claimed. F5 — Persistence & packaging remains unstarted.
