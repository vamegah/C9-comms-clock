---
sessionId: session-261223-155022-1gqx
---

# Discovery

### Evidence and scope
- Read the requested governance, v2 and v1 requirements, README and implementation status; inspected all three ADRs, the tracked source/test/fixture layout, project file, workflows, scripts, configuration and parameter placeholders.
- `src/{core,adapter,service,ui}` and `tests/{unit,integration,contract,golden,property}` contain README placeholders, not application code or executable tests. `data/fixtures` has no dataset; `data/calls.json`, SQL migrations and locale files are absent. `data/parameters.json` is a placeholder.
- `C9-CommsClock.csproj` targets .NET 8, enables nullable and warnings-as-errors, and declares no packages. The ADRs are proposed, not accepted. The CI workflow only checks scaffold structure; the release workflow and several Makefile targets are placeholders. `scripts/check_provenance.py` explicitly exits unimplemented.
- Discovery only: no files changed, dependencies installed, live services called, credentials created, or tests executed. All implementation and test paths below are **proposed**, unless identified as existing scaffolds. A mapping is not evidence that a requirement is satisfied.

### v1 reconciliation
The v1 FR IDs are a separate namespace and have no explicit tiers; do not confuse them with the identically numbered v2 FRs.
- **v1 FR-1:** retain the 5-second state display, 45-second decision, early lock and 8-second reveal where compatible; v2 FR-5/6 add the guarded Reset state and cancellation. The precise start-to-finish timing boundary needs resolution against NFR-8’s <60-second full cycle.
- **v1 FR-2:** retain exactly four prewritten call options and no runtime text generation; v2 FR-9 adds design-source/rationale validation. The v1 `RoundState` fields and fixture origin remain baseline details where compatible with NFR-6 and v2 FR-10; they do not supply a complete dataset schema.
- **v1 FR-3:** retain pure, deterministic, no-randomness outcome computation and design-sourced parameters; v2 FR-8/9 deepen the contract. The example modifier vectors are not a complete scoring formula, and the text calls them four-dimensional while showing three fields. Do not treat example values or an invented formula as approved data.
- **v1 FR-4:** retain the stored baseline, comparison display and ≥14pt disclaimer, subject to v2 FR-10/11: precompute offline, checksum fixtures and never recompute the baseline at runtime. Median-score definition and ties are unspecified.
- **v1 FR-5:** retain the matching state/options, operator vote keys 1–4 and counts/percentages; v2 FR-12/13 supersede the single `--second-screen` window with separate processes and resilient local IPC.
- **v1 FR-6:** retain the local pro-versus-crowd display and confirmed staff reset; v2 FR-15–17 supersede the leaderboard shape with the versioned schema, locking and atomic writes. Definitions of crowd wins and zero-vote percentages need approval.
- **v1 FR-7:** retain venue-offline operation and no HTTP calls; reconcile its no-network wording and v2’s no-network-layer guard with FR-12’s named-pipe-or-loopback option before selecting transport. No network egress is permitted.
- **v1 FR-8:** retain original/CC0 assets and credits; v2 FR-20 expands lint coverage to all `data/*.json` and asset filenames. Retain the v1 non-goals and model-not-prediction rule, and the v1 tests where not replaced by stronger v2 tests.

### Decisions and stop conditions
- **Configuration:** shared NFR-1 requires `config/app.yaml` in a specific precedence; v2 FR-1 names `appsettings.json` instead. Obtain a human-approved ordering or requirements clarification; do not silently discard either.
- **IPC/offline:** FR-12 permits named pipes or loopback, while the v1 offline rule and v2 guard forbid a network layer. Prefer considering named pipes, subject to explicit approval and platform validation; do not infer that loopback is allowed. Resolve process ownership, version envelope behavior and reconnect/backoff without adding an endpoint.
- **Data and engine:** obtain a permitted, labeled dataset or explicitly approved synthetic fixture, complete manifest/checksum canonicalization and schema, exact outcome formula, boundedness/risk/symmetry definitions, baseline median/tie rule and checksum; do not fabricate them. Determine `dataset_id` and `n` for displayed/exported counts and percentages and define `INSUFFICIENT DATA` cases.
- **Errors and health:** only `C9-DATA-001` and `C9-CONFIG-006` are specified; approve remaining stable codes, desktop error presentation and the category-3 status/health equivalent before claiming complete NFR-5 or the generic readiness gate.
- **Reproducibility:** NFR-14 demands both a UTC `generated_at` and byte-identical re-derivation; define the timestamp as a controlled input or obtain another approved resolution. Specify model identity/hash for the design model and audit-chain canonicalization.
- **Conflicting cross-project text:** the shared document says EXT must exist with tests, while v2 §6.2 permits cutting EXT and governance says implement it only if time and gates permit. Generic `/readyz`, OpenAPI, load-test, metric-hover and Python commands must be reconciled with category-3 status-file/CLI and desktop requirements, not silently converted into new endpoints.
- **Approvals:** accept relevant ADRs before material architecture changes; approve package additions and record pinned version, purpose, license and actual CVE scan date. Resolve security-boundary, schema and API changes first. No GRID endpoint or external contract is specified: do not call a live service. If a later explicitly authorized data import requires one, verify its official documentation and record URL, date, version and exact evidence before coding.

### Scaffold conflicts
`config/app.yaml` exists but is empty and `appsettings.json` is absent; the Makefile still mentions Python `ruff`/`mypy` and has echo-only gate targets; the category-3 requirements instead specify .NET equivalents. `.github/workflows/ci.yml` and `release.yml` are scaffolds, not the specified CI/release pipelines. No calls, dataset, migration, model, UI, executable tests, installed runtime packages or accepted ADRs are present. `scripts/check_enterprise.py` does not yet enforce the full v2 checklist. Do not rely on the current `make gate` output as a release result.

# NFR inventory

### Traceability
All paths below are proposed except existing scaffolds explicitly named. Test abbreviations: `U=tests/unit`, `I=tests/integration`, `C=tests/contract`, `G=tests/golden`, `P=tests/property`. Tests listed are planned acceptance evidence, not results. The actual source/test directories currently contain only README files.

| ID / tier | Requirement and acceptance | Proposed implementation / existing scaffold | Proposed tests |
|---|---|---|---|
| NFR-1 [CORE] | Layered configuration, startup validation and field-level nonzero errors | `src/service/Configuration.cs`, existing `config/app.yaml`, possible `appsettings.json` only after precedence decision | `I/ConfigurationTests.cs`: precedence, invalid fields, exit |
| NFR-2 [CORE] | Secrets hygiene, documented keys, missing-secret failure, gitleaks | `src/service/Configuration.cs`, existing `.env.example`, `.github/workflows/ci.yml` | `I/SecretsTests.cs`: required/missing and log hygiene; CI scan |
| NFR-3 [CORE] | Structured JSON stdout/rotating logs with `ts`, `level`, `logger`, `event`, `request_id`, `dataset_id`; configurable level/no PII | `src/service/Logging.cs` | `I/LoggingTests.cs`: fields, rotation, redaction |
| NFR-4 [CORE] | Category-3 status file and `--health`; readiness validates config, dataset and model; equivalent metrics need clarification | `src/service/Health.cs`, `src/Program.cs` | `I/HealthTests.cs`: status and exits, ready/not-ready |
| NFR-5 [CORE] | Typed errors, stable codes/statuses and API envelope where applicable | `src/core/Errors.cs`, `src/service/ErrorMapping.cs` | `U/ErrorTaxonomyTests.cs`, `C/ErrorContractTests.cs` |
| NFR-6 [CORE] | Validate dataset ID, schema version, SHA-256, row count, synthetic flag, created-at; refuse corrupt data | `src/adapter/DatasetLoader.cs`, `src/core/DatasetManifest.cs`, `data/fixtures/states.json` | `I/DatasetIntegrityTests.cs`: valid, checksum/schema/header rejection |
| NFR-7 [CORE] | Idempotent versioned SQLite migrations, `schema_migrations`, documented downgrade | `migrations/0001_init.sql`, `src/adapter/MigrationRunner.cs`, `docs/operations.md` | `I/MigrationTests.cs`: repeat and recorded versions |
| NFR-8 [CORE] | Category-3 transition <16ms, complete round <60s, cold start <5s, asserted | `src/core/RoundStateMachine.cs`, `src/service/Host.cs` | `I/PerformanceBudgetTests.cs`: measured budgets with approved clock/timing definition |
| NFR-9 [CORE] | Pure computation and explicit recorded seed if randomness used; 100× identical hashes | `src/core/OutcomeEngine.cs`, `data/parameters.json` | `P/DeterminismTests.cs`: every core computation 100×; game FR-8 forbids outcome randomness |
| NFR-10 [CORE] | Validate boundaries, parameterized SQL, path guard, analyzers, dependency audit | `src/adapter/PathGuard.cs`, `src/adapter/Database.cs`, `C9-CommsClock.csproj`, `.github/workflows/ci.yml` | `U/PathGuardTests.cs`, `I/BoundarySecurityTests.cs`; CI analyzers and audit |
| NFR-11 [CORE] | Keyboard play, high contrast, ≥14pt disclaimer, documented screenshot checklist | `src/ui/PlayerView.axaml`, `src/ui/Accessibility.cs`, `docs/a11y.md` | `I/AccessibilityTests.cs`: keyboard, contrast mode and disclaimer; checklist/screenshot evidence |
| NFR-12 [EXT] | All user-facing strings extracted to English lookup | `locales/en.json`, `src/ui/Strings.cs` | `U/LocalizationTests.cs`: lookup and literal guard; FR-11’s disclaimer extraction is CORE |
| NFR-13 [CORE] | Single-file self-contained .NET publish and Windows installer script | `C9-CommsClock.csproj`, `Makefile`, existing `scripts/install-booth.ps1` | `I/PublishedOfflineTests.cs`: published artifact launches offline; installer coverage |
| NFR-14 [CORE] | Complete six-field provenance and byte-rederivable exported artifacts | `src/core/Provenance.cs`, `src/adapter/ArtifactWriter.cs`, existing `scripts/check_provenance.py` | `G/ArtifactProvenanceTests.cs`: all fields and byte equality with controlled inputs |
| NFR-15 [CORE] | Offline unit/integration/contract/golden/property pyramid, ≥80% `src/core` line coverage | `tests/`, `C9-CommsClock.csproj`, `.github/workflows/ci.yml` | `U/`, `I/`, `C/`, `G/`, `P/`; coverage gate; clarify desktop contract scope |
| NFR-16 [CORE] | .NET format verification, nullable, warnings-as-errors, CI | existing `C9-CommsClock.csproj`, `Makefile`, `.github/workflows/ci.yml` | CI `dotnet format --verify-no-changes` and build; no pass asserted |
| NFR-17 [CORE] | CI matrix, lint/type/unit/integration/provenance/package/upload and release workflow | existing `.github/workflows/ci.yml`, `.github/workflows/release.yml`, `Makefile` | CI workflow execution and offline package smoke evidence |
| NFR-18 [CORE] | Required README, methodology ≤1200 words, architecture/dataflow, operations, ≥3 ADRs, provenance | existing `README.md`, `docs/{methodology,architecture,operations,provenance}.md`, `docs/adr/` | `I/DocumentationGuardTests.cs`: files/content/word limit; human approval of ADRs |
| NFR-19 [CORE] | Append-only, hash-chained audit of loads, exports and sessions with required fields | `src/adapter/AuditLog.cs`, `src/service/AuditService.cs` | `I/AuditLogTests.cs`: required events and tamper detection |
| NFR-20 [EXT] | Backup/restore checksums, RPO documentation and atomic leaderboard recovery | `src/service/Backup.cs`, `Makefile`, `docs/operations.md` | `I/BackupRestoreTests.cs`: archive, checksum rejection, restore and interrupted write |
| NFR-21 [CORE] | Missing model starts degraded, reports not-ready, UI disables prediction; checksum failure refuses serving and logs `C9-DATA-001` | `src/service/Health.cs`, `src/ui/PlayerViewModel.cs`, `src/adapter/DatasetLoader.cs` | `I/DegradationTests.cs`: missing model and corrupt dataset |
| NFR-22 [CORE] | Pinned runtime deps, licenses, CVE scan, root license, generated notices | existing `DEPENDENCIES.md`, `LICENSE`, `THIRD_PARTY_NOTICES.md`, `.github/workflows/ci.yml` | `I/DependencyHygieneTests.cs`; actual audit/notice generation |
| NFR-23 [EXT] | SemVer, VERSION, per-phase changelog and artifact code version | existing `VERSION`, `CHANGELOG.md`, `src/core/Provenance.cs` | `U/VersioningTests.cs`, `G/ArtifactProvenanceTests.cs` |
| NFR-24 [CORE] | LLM off default path; validate outputs, reference factual claims, audit AI actor/reviewer | `src/service/AiGovernance.cs`, `src/adapter/AuditLog.cs` only if applicable/approved | `I/AiGovernanceTests.cs`: default disabled, schema and reviewer audit; clarify build-agent applicability |

# FR inventory

### v2 functional requirements
Paths are proposed implementation units unless a path already exists as a scaffold. Test abbreviations are defined in the NFR inventory. The v2 FR numbering is distinct from v1.

| ID / tier | Requirement and acceptance | Proposed implementation / existing scaffold | Proposed tests |
|---|---|---|---|
| FR-1 [CORE] | Generic host, DI, validated startup configuration | `src/Program.cs`, `src/service/Host.cs`, `src/service/Configuration.cs` | `I/HostTests.cs`: registration/startup and configuration |
| FR-2 [CORE] | Avalonia + CommunityToolkit MVVM, logic-free views, independent VM tests | `src/ui/PlayerView.axaml`, `src/ui/PlayerViewModel.cs` | `U/PlayerViewModelTests.cs` |
| FR-3 [CORE] | Serilog JSON stdout/rotation with `ts`, `level`, `event`, `session_id`, `state` | `src/service/Logging.cs` | `I/LoggingTests.cs`: union with NFR-3 fields |
| FR-4 [CORE] | `--health` status/exit and headless full-cycle `--smoke` | `src/Program.cs`, `src/service/Health.cs`, `src/service/SmokeRunner.cs`, `Makefile` | `I/HealthTests.cs`, `I/SmokeTests.cs` |
| FR-5 [CORE] | Pure guarded table-driven Idle/ShowState/Decision/Reveal/Reset FSM; illegal transitions log | `src/core/RoundStateMachine.cs`, `src/service/RoundController.cs` | `U/RoundStateMachineTests.cs`: all legal/illegal edges and log |
| FR-6 [CORE] | Cancellation-token timers, early cancel and clean shutdown; no un-tokened delay | `src/service/RoundController.cs` | `I/TimerCancellationTests.cs`: early lock, shutdown, delay guard |
| FR-7 [CORE] | Detect stale `session.lock`, rotate session, recover Idle and log `RECOVERED` | `src/adapter/SessionRecovery.cs`, `src/service/Host.cs` | `I/SessionRecoveryTests.cs`: stale/fresh/missing lock and rotation |
| FR-8 [CORE] | Pure deterministic `(RoundState, callId, parameters)` outcome; no randomness, clock or I/O; FsCheck properties | `src/core/OutcomeEngine.cs`, `src/core/RoundState.cs` | `P/OutcomePropertiesTests.cs`: idempotence, risk monotonicity, gold sign symmetry and bounds |
| FR-9 [CORE] | `calls.json` and `parameters.json` entries have design source/rationale; missing gives `C9-CONFIG-006` | `data/calls.json`, existing `data/parameters.json`, `src/adapter/DesignParametersLoader.cs` | `I/DesignParametersTests.cs`: valid and missing metadata |
| FR-10 [CORE] | Baseline precomputed per state, stored with checksum, never computed at runtime | `src/core/BaselineCalculator.cs`, `src/adapter/DatasetLoader.cs`, `data/fixtures/states.json`, `scripts/precompute-baselines.cs` | `I/BaselineFixtureTests.cs`: stored equals offline computation; no runtime recompute |
| FR-11 [CORE] | Reveal disclaimer in `locales/en.json` at ≥14pt | `locales/en.json`, `src/ui/RevealView.axaml`, `src/ui/Strings.cs` | `I/AccessibilityTests.cs`: exact text and size |
| FR-12 [CORE] | Separate player and crowd processes, local IPC `{state,votes,tally,session_id}` with versioned envelope | `src/service/IpcEnvelope.cs`, `src/adapter/LocalIpc.cs`, `src/Program.cs` | `C/IpcEnvelopeTests.cs`, `I/TwoProcessTests.cs` |
| FR-13 [CORE] | Drop reconnect/backoff; absent crowd gives zero votes, player continues; both log | `src/service/CrowdConnection.cs`, `src/adapter/LocalIpc.cs` | `I/IpcRecoveryTests.cs`: mid-round drop, degraded mode and reconnect |
| FR-14 [EXT] | Reject protocol-version mismatch with clear message/log | `src/service/IpcEnvelope.cs`, `src/adapter/LocalIpc.cs` | `C/IpcVersionTests.cs` |
| FR-15 [CORE] | Kiosk exit controls, inactivity-to-Idle, confirmed staff reset, no file dialogs | `src/ui/KioskController.cs`, `src/service/RoundController.cs` | `I/KioskTests.cs`: key handling, timeout and confirmation |
| FR-16 [CORE] | All persistent files temp-then-rename; interrupted temp write preserves previous valid file | `src/adapter/AtomicFileWriter.cs` | `I/AtomicFileTests.cs`: truncate temporary file and verify old data |
| FR-17 [CORE] | Locked local leaderboard with version, offline flag, sessions, player/crowd wins, timestamp | `src/adapter/LeaderboardStore.cs`, `data/leaderboard.json` | `I/LeaderboardTests.cs`: schema, concurrent updates, reset |
| FR-18 [EXT] | Local PII-free session event telemetry and summary export; no egress | `src/adapter/TelemetryLog.cs`, `src/service/TelemetryExport.cs` | `I/TelemetryTests.cs`, `G/TelemetryExportTests.cs`: events, no PII, complete provenance |
| FR-19 [EXT] | Backup data/config and checksum-verified restore | `src/service/Backup.cs`, `Makefile` | `I/BackupRestoreTests.cs` |
| FR-20 [CORE] | Prohibited-mark lint over `data/*.json`, asset filenames and credits; each asset credited | `scripts/check_assets.sh`, existing `assets/CREDITS.md`, `.github/workflows/ci.yml` | `I/AssetLintTests.cs`: positive/negative marks and missing credits |
| FR-21 [CORE] | Keyboard, high contrast, focus, ≥14pt disclaimer, option screen-reader labels, checklist | `src/ui/PlayerView.axaml`, `src/ui/Accessibility.cs`, `docs/a11y.md` | `I/AccessibilityTests.cs`: headless UI and checklist evidence |
| FR-22 [CORE] | Self-contained single-file publish; packaged `--smoke` with networking disabled | `C9-CommsClock.csproj`, `Makefile` | `I/PublishedOfflineTests.cs` |
| FR-23 [EXT] | Windows and Linux booth installers copy published artifact, create data/default config and shortcut | existing `scripts/install-booth.ps1`, `scripts/install-booth.sh` | `I/InstallerTests.cs`: both platforms and shortcut |

NFR-13’s Windows installer requirement is CORE even though FR-23’s broader two-platform installer is EXT; obtain clarification rather than letting an EXT decision block the CORE obligation. FR-14’s mismatch behavior is EXT, but FR-12’s versioned envelope itself is CORE.

# Gates and first slice

### Exact v2 build order and gates
The labels and original gates below preserve `docs/requirements/project-v2.md` §6.1. Category-3 adaptations are conditional on resolving the identified conflicts; they do not authorize new APIs or invented requirements.
1. **Foundation:** NFR-1, 2, 3, 5, 6, 7 + FR data layer + migrations. Gate: service starts, `/readyz` green, checksum enforced. For this desktop category, agree the NFR-4 status/CLI equivalent of `/readyz` before evaluating the gate.
2. **Core:** deepened analytics FRs + property/determinism tests. Gate: determinism 100×, coverage ≥80%.
3. **Service & contract:** FastAPI/Rider host, OpenAPI, error envelope, tracing, health/metrics. Gate: contract test, load test within p95 budget. Resolve applicability for the fixed Rider/.NET desktop and its category-3 budgets; do not introduce FastAPI/OpenAPI or HTTP endpoints on assumption.
4. **Artifacts & audit:** NFR-14 provenance block, hash-chained audit, audit verify. Gate: golden-file + audit chain.
5. **UI:** thin client, provenance-on-hover, a11y walkthrough, degradation. Gate: a11y checklist signed. Resolve applicability of generic hover wording to the game without inventing features.
6. **Hardening [EXT]:** RBAC-lite, scheduling, import/export, i18n extraction, backup/restore, installer, telemetry. Apply only identified CommsClock NFR/FR requirements; RBAC and scheduling are not authorized here. EXT must not block CORE under the project governance; resolve the contradictory shared tier wording.
7. **Docs & video:** ADRs, architecture, operations, methodology, 3-minute offline demo. Record completion only with actual evidence.

### First small CORE slice — conditional, not started
Choose **NFR-5 typed error taxonomy only** in the Foundation phase: define the five required error types in `src/core/Errors.cs`, preserving the two explicitly specified codes where applicable. Add focused offline unit coverage in `tests/unit/ErrorTaxonomyTests.cs`. The remaining stable-code assignments, HTTP statuses/envelopes and desktop boundary behavior are explicitly deferred pending clarification; this slice alone does not complete NFR-5.

No application or schema changes, package installation, live calls, credentials or tests are authorized by this discovery. Before any future implementation, obtain approval of the slice, agree how to assign unspecified codes, and approve and document the test dependency versions/license/CVE evidence if required. The future implementer must run only approved offline tests and relevant .NET checks, report actual commands/results, and inspect the complete diff; no test result is asserted here. Approve or resolve the listed conflicts before implementation.

# Delivery Steps

### ✓ Step 1: Define configuration and integrity errors
The Foundation taxonomy represents configuration and data-integrity failures without performing I/O.
- After explicit approval, add `ConfigError` and `DataIntegrityError` to `src/core/Errors.cs`.
- Preserve the specified `C9-CONFIG-006` and `C9-DATA-001` cases without inventing other stable codes.
- Add focused offline tests in `tests/unit/ErrorTaxonomyTests.cs`, subject to approval of any required test dependencies.

### ✓ Step 2: Complete the remaining core error types
The five NFR-5 error categories are represented and independently testable, without claiming the complete error contract is implemented.
- Add `InsufficientDataError`, `NotFoundError` and `ValidationError` in `src/core/Errors.cs`.
- Extend `tests/unit/ErrorTaxonomyTests.cs` to verify type behavior and approved code handling.
- Defer desktop boundary presentation, HTTP mappings and unspecified codes until their contracts are approved; run approved offline checks and report only actual results.

### ✓ Step 3: Implement the approved FR-1 host slice
- Add the generic host, validated `AppOptions`, and amended `src/appsettings.json` configuration path.
- Add offline xUnit coverage for startup validation, configuration precedence, `--health`, invalid configuration and the stray-YAML warning.
- Document only approved dependencies/configuration keys and record implementation status from execution evidence.

# Approved Foundation implementation

The newer approved Foundation issue supersedes the earlier conditional-stop note above for this slice. Scope is limited to FR-1, FR-1A, FR-3, FR-4, FR-9, the approved synthetic fixture producer and SQLite migrations; FR-5, FR-8, FR-10–FR-23, UI, IPC, leaderboard and telemetry remain out of scope.

Approved clarifications: `C9_CONFIG_PATH` is a bootstrap override for selecting the JSON file (default `src/appsettings.json`); audit rows use compact UTF-8 JSON in SQL column order, SHA-256, and 64 zeroes for the initial `prev_hash`.

Storage schema resolution: `docs/requirements/03-commsclock.md` §10 supplies the exact `schema_migrations`, `sessions`, and `audit_log` definitions and `ix_audit_ts`; use that DDL exactly. The task-approved compact UTF-8 JSON/SHA-256 hash convention supplies the audit-chain serialization and genesis value.

### ✓ Step 4: Implement and verify the approved Foundation slice
- Configure host/options/logging, `--health`, `--smoke`, and the exact six documented non-secret environment keys.
- Generate and validate the approved synthetic fixture, model contract, manifest checksums, and dataset-load audit.
- Add embedded, idempotent SQLite migrations and the specified storage dependency.
- Add the required integration/unit coverage before claiming any scoped FR complete; update dependency/status/JetBrains evidence from actual results.
- Run build, tests, format, dependency audit, and applicable repository checks; do not modify `Makefile` or either guard script, and do not commit.

### ✓ Step 5: Implement and verify F1 outcome engine
- Implement the pure FR-8 scorer over typed `RoundState`, call definitions, and the approved `parameters.json` values; keep file I/O outside `src/core`.
- Add FsCheck properties and FR-8/FR-10 fixture parity tests for every state, call score, and stored baseline; do not recompute baselines at runtime.
- Mark `outcome_engine` ready only after the engine lands, then update F1 traceability and JetBrains evidence from actual test results.
- Run the F1 property/parity suite, regression tests, build, format, coverage, and applicable offline gates; preserve the existing Foundation work and do not start F2 or commit.

### ✓ Step 6: Implement and verify F2 FSM & lifecycle
- Implement only FR-5, FR-6 and FR-7. Use `Idle → ShowState → Decision → Reveal → Idle`; a confirmed Reset request from any non-Reset state enters Reset, then Reset returns to Idle. Keep the FSM deterministic and I/O-free; the controller logs `C9-STATE-001` and returns to Idle after illegal transitions.
- Preserve v1’s 5-second ShowState, 45-second Decision and 8-second Reveal timings. Use cancellation-token-based delays, cancel the decision timer on early lock, and ensure shutdown awaits/cancels outstanding timer work. Do not implement the UI confirmation chord or FR-15 kiosk behavior.
- For FR-7, identify stale ownership by process liveness using a lock record with PID and process-start timestamp; archive an existing `data/session.json` as `data/session.recovered.<UTC timestamp>.json` without pruning prior archives, recover to Idle, and log `RECOVERED`/`C9-STATE-002`.
- Add table-driven FSM, timer cancellation/no-untokened-delay, and stale/fresh/missing-lock recovery tests. Update traceability, implementation status and JetBrains evidence only from actual test results.
- Run F2 tests, regression suite, build, format, coverage and applicable offline gates; preserve all existing uncommitted F0/F1 changes, do not modify guard scripts or Makefile, and do not commit.

### ✓ Step 7: Implement and verify F3 UI
- Implement only FR-2, FR-11 and FR-15; keep views logic-free, keep view models independently testable, and reuse the existing round lifecycle/configuration without starting F4 or later requirements.
- Add the non-dismissible localized Reveal disclaimer at a tested size of at least 14 pt, and implement the approved kiosk/idle/reset/exit behavior without file dialogs.
- Add view-model and headless UI tests for the F3 gate, then update dependency/license/CVE evidence, implementation traceability and JetBrains evidence only from actual results.
- Run F3 tests, regression suite, build, format, coverage, dependency audit and applicable repository checks; preserve prior uncommitted work, do not modify guard scripts or Makefile, and do not commit.
- Approved package pins: Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent and Avalonia.Headless.XUnit 11.1.5; CommunityToolkit.Mvvm 8.3.2.
- Compatibility correction: `Avalonia.Headless.XUnit` 11.1.2 resolved an incompatible headless runtime; user approved 11.1.5 to align with the app packages.
- Security correction approved: the user authorized direct `Tmds.DBus.Protocol` 0.21.3 to override the High advisory in Avalonia.FreeDesktop's minimum 0.16.0 dependency; the official advisory identifies 0.21.3 as patched.
- Approved FR-15 behavior: `Ctrl+Alt+Shift+Q` exits kiosk mode; `R` arms inline reset confirmation and `Ctrl+Alt+Shift+R` confirms while any other key cancels; any keyboard/pointer input resets `C9_SESSION_IDLE_SEC`, expiry in any phase returns to Idle; rounds cycle through fixture array order and wrap.
- Approved round interactions: Idle shows a Start Round control; a confirmed reset returns to Idle without consuming the current fixture state; an unselected 45-second timeout shows a no-call-selected message in Reveal and does not compute or compare a player score.

### ✓ Step 8: Preserve Foundation fixture checksums across platforms
- Add `.gitattributes` rules forcing LF for `data/*.json`, `data/fixtures/*.json`, and `scripts/generate_fixture.py` so raw-byte checksums and generator identity remain stable on Windows and Linux.
- Normalize only line endings in those tracked files; do not regenerate or otherwise change fixture content or generator logic.
- Run `scripts/generate_fixture.py --verify`, the integration regression suite, and the existing unit harness; record actual results before later implementation work.

### ✓ Step 9: Complete Phase 0 Category 3 audit
- Read every authoritative file and inspect actual implementation, test, asset, CI, build, publish, and booth-install configuration before proposing further changes.
- Create `docs/compliance/category-3-riot-policy.md` and `docs/compliance/category-3-gap-analysis.md` with evidence-based compliance, originality, legal, asset, test, packaging, and deployment findings; identify the Developer Portal question without claiming an exemption.
- Do not modify application code, run live services, install dependencies, or begin Phase 1. Inspect the complete diff, record the audit status, report findings, and stop for review.

### ✓ Step 10: Verify the approved FR-7 sharing-retry correction
- Resume only after Phase 0 audit review. The in-progress working tree already contains the approved exact-HRESULT retry helper and focused tests; verify the code and full regression before marking FR-7 complete.
- Retry only `IOException` with HRESULT `0x80070020` using 100/200/400/800/1600 ms backoff; propagate the original failure after retries. Do not expand to other errors or operations.
- Run F2 recovery tests, full integration suite, build, format, and applicable offline gates. Do not modify guard scripts or Makefile.

### ✓ Step 11: Complete and verify F4 Two-screen
- Implement and verify only CORE FR-12 and FR-13; leave EXT FR-14 deferred while CORE remains incomplete.
- Use named pipes, launched with `--crowd` on the same executable; the player owns the pipe server and the crowd process connects as a client.
- Record the approved architecture in `docs/adr/0004-named-pipe-two-screen-ipc.md` before implementation.
- Use newline-delimited UTF-8 JSON with `protocol_version: 1`; `state` contains the current phase, validated fixture, `dataset_id`, `n`, and `synthetic` metadata from the validated load result. `votes` is an array of newly selected call IDs, `tally` is a `call_id`-sorted array of per-call counts and formatted percentages, and `session_id` identifies the round. Omit unused payloads as JSON null.
- On drops, retry indefinitely with exponential backoff from 250 ms, doubling to a 5-second cap and resetting after successful connection; player continues with zero crowd votes. Display `INSUFFICIENT DATA` for percentages when total votes are zero.
- Add offline contract, two-process, and disconnect/reconnect tests; update traceability and JetBrains evidence only from actual test results. Run the F4 suite, regression tests, build, format, coverage, dependency audit, and applicable repository checks; do not modify guard scripts or Makefile. Stop before F5.

### Owner-approved scope reconciliation
- Keep F4 limited to the approved version-1 FR-12/13 envelope. The added product-brief player-choice, leading-crowd, and final-result/explanation displays remain outstanding; do not claim full Phase 6 compliance.
- After reporting F4, reopen FR-11 for the exact mandatory Riot legal notice before any later phase. Stop for review before beginning that correction or F5.

### ✓ Step 12: Correct FR-11 with the mandatory Riot legal notice
- Keep the existing “Design model, not a prediction” Reveal disclaimer unchanged and separately visible.
- Add the exact approved Riot legal text to the player’s visible About/Legal area, available throughout play, readable, keyboard-accessible, and exposed to screen readers.
- Add a headless UI test for the exact wording, minimum readable size, and persistent visibility; update implementation status and append the FR-11 prompt/result to `docs/jetbrains-log.md` from actual test evidence.
- Run the FR-11 UI tests, full regression suite, build, format, dependency and applicable offline gates; inspect the full diff. When green, commit, push, open a PR, wait for checks, and merge; stop before F5.

### ! Step 13: Implement and verify F5 persistence & packaging
- Implement only F5 CORE FR-16, FR-17, FR-20, FR-21 and FR-22, plus the CORE Windows installer obligation in NFR-13; do not implement EXT FR-18, FR-19 or FR-23.
- Preserve existing session/IPC/UI behavior. Use atomic replacement for persistent JSON, add a locked aggregate leaderboard, asset governance checks, complete the category-3 accessibility requirements, and verify a self-contained offline publish and Windows installer.
- Owner-approved FR-17 rules: aggregate booth-wide counters only; `sessions` increments on every completed Reveal; `player_wins` increments when the selected call beats the stored baseline; `crowd_wins` increments when a unique plurality call beats that baseline, while no votes or a tied plurality do not count as a crowd win. No identities, per-player scores, ordered rankings, or skill ratings.
- Owner-approved FR-17 schema marker: `schema_version` is the JSON string `"1.0.0"`.
- Owner-approved provenance interpretation: `sessions`, `player_wins`, and `crowd_wins` are operational event counters, not dataset-derived metrics; retain the approved aggregate schema and show the validated current dataset label separately.
- Owner-approved FR-17 lock policy: wait at most 5 seconds in 10 ms increments for exact `0x80070020` lock contention; then report `C9-IO-001` without modifying the existing leaderboard.
- Owner-approved FR-16 retry correction: retry only `IOException` HRESULT `0x80070020` on temp-to-target rename and temporary-file cleanup, with 100/200/400/800/1600 ms delays; all other errors/operations remain immediate failures. On exhaustion report `C9-STORAGE-001` and preserve the previous target.
- `SessionRecovery` uses the shared writer's no-inner-retry mode so the existing F2 `SessionFileRetry` remains the only retry layer for session recovery.
- Preserve the v1 aggregate `PRO : CROWD` win-total display on the crowd screen using the local leaderboard store; do not extend the approved F4 IPC envelope for this display.
- Owner-approved FR-20 denylist scope: the explicitly named product marks `Riot Games`, `League of Legends`, and `VALORANT`, with the exact mandatory legal notice exempted; this is not exhaustive coverage of every character, ability, item, or map name.
- Owner-approved NFR-13 Windows installer scope: install per-user under LocalAppData and create a current-user Start Menu shortcut; no elevation or machine-wide install.
- Owner-approved FR-21 interaction: both displays expose a non-persisted in-app high-contrast toggle and keyboard-accessible A-/A+ text-scale controls bounded from 100% to 200%.
- The packaged offline-smoke test must run under a temporary executable-scoped outbound firewall block in the ephemeral Windows CI runner and remove its rule in `finally`; local runs do not alter the developer machine firewall.
- Blocked before final verification: the PowerShell terminal began exiting with code `-1066598274` even for `Write-Output`, so the latest schema/lock-timeout test additions, complete regression, and final Git diff checks remain unverified. Resume only after restoring a working terminal; do not commit or push unverified changes.
- Test first in `tests/integration/`: atomic replacement/truncated-temp preservation and session/health integration; leaderboard schema, reset, deterministic win counting, and cross-process concurrency; asset-checker negative/positive cases including the legal-notice exception and missing-credit/license cases; player/crowd high-contrast and accessible keyboard/focus behavior; and packaged single-file smoke plus installer behavior.
- Planned implementation touchpoints: new `src/Data/AtomicFileWriter.cs` and `LeaderboardStore.cs`; reuse them in `SessionRecovery`, health output, and player Reveal/reset; add `scripts/check_assets.sh` and its CI invocation; update player/crowd UI and `docs/a11y.md`; implement the per-user `scripts/install-booth.ps1`; add the Windows single-file publish profile/test and update implementation/JetBrains evidence.
- Do not modify `Makefile`, `scripts/check_enterprise.py`, or `scripts/check_provenance.py`; add F5 tests and traceability/evidence only from actual results.
- After those decisions, run focused F5 tests, full regression, build, format, coverage, dependency audits, asset validation, publish/installer verification, and applicable repository checks; inspect the full diff. When green, commit, push, open a PR, wait for checks, and merge; stop before any later phase.