# Enterprise Requirements v2

4. Document 3 — C9 CommsClock v2 (Category 3: Event Mini Game)
4.1 Scope elevation
v1 MVP: deterministic outcome model + 45-second round flow + crowd screen + leaderboard.
v2 enterprise: MVVM + DI + host lifecycle, an explicit state machine with guarded transitions, a two-process booth architecture with resilient IPC, kiosk hardening, atomic persistence, crash recovery, single-file offline publish, headless UI tests, and property-based tests on the outcome engine.

4.2 Non-goals (unchanged, still enforced)
Riot names/art/abilities/items · online multiplayer · accounts · cloud leaderboards · aim training · roguelite progression · any outcome randomness · any claim the model is a prediction.

4.3 Architecture (new)
ID	Requirement	Acceptance	Tier
FR-1	Host + DI	Microsoft.Extensions.Hosting generic host; services registered in Program.cs; config via appsettings.json + env C9_* + CLI, validated on start (ValidateOnStart).	CORE
FR-2	MVVM	Avalonia + CommunityToolkit.Mvvm; views have no logic; view models are unit-tested without the UI.	CORE
FR-3	Logging	Serilog JSON to stdout + rotating file; every line has ts, level, event, session_id, state.	CORE
FR-4	Health & smoke	--health writes a status file and exits 0/1; --smoke runs one full cycle headlessly (Idle → ShowState → Decision → Reveal) and exits 0. Required by the Makefile gate.	CORE
4.4 State machine (deepened)
ID	Requirement	Acceptance	Tier
FR-5	Explicit FSM	States Idle, ShowState, Decision, Reveal, Reset. Transitions table-driven with guards; illegal transition throws InvalidTransitionError and is logged. State machine is a pure class, fully unit-tested.	CORE
FR-6	Timers & cancellation	All timers use CancellationToken; skipping early cancels the decision timer; app shutdown cancels cleanly with no dangling task. Test asserts no Task.Delay without a token.	CORE
FR-7	Crash recovery	On start, if session.lock exists and is stale, recover to Idle, log RECOVERED, and rotate the previous session file.	CORE
4.5 Outcome engine (deepened)
ID	Requirement	Acceptance	Tier
FR-8	Deterministic engine	Pure function of (RoundState, callId, parameters). No Random, no clock, no I/O. FsCheck property tests: idempotence, monotonicity in risk, symmetry of gold_swing sign, bounded output.	CORE
FR-9	Design parameters contract	data/calls.json and data/parameters.json entries carry source: "design" + rationale. Startup validates presence; missing → C9-CONFIG-006.	CORE
FR-10	Baseline precompute	Baseline per state computed offline and stored in fixtures with a checksum; runtime never recomputes baseline. Test asserts stored baseline matches offline recompute.	CORE
FR-11	Mandatory disclaimer	Reveal screen renders "Design model, not a prediction" at ≥ 14pt; string lives in locales/en.json; a11y test asserts presence and size.	CORE
4.6 Two-screen booth architecture (new)
ID	Requirement	Acceptance	Tier
FR-12	Process split	Player app and crowd app are separate processes; a shared local IPC (named pipe or loopback socket) carries {state, votes, tally, session_id} messages with a versioned envelope.	CORE
FR-13	Resilient IPC	Crowd app reconnects on pipe drop with backoff; player app treats crowd absence as degraded (votes = 0) and continues; both log the event. Test simulates a drop mid-round.	CORE
FR-14	Protocol versioning	Envelope carries protocol_version; mismatch logs and refuses to connect with a clear message.	EXT
FR-15	Kiosk hardening	--kiosk disables exit shortcuts except the staff chord; auto-return to Idle after inactivity (configurable); staff reset R requires a confirm chord; no file dialogs.	CORE
4.7 Persistence & telemetry
ID	Requirement	Acceptance	Tier
FR-16	Atomic writes	All persistent files written temp-then-rename; a simulated power-cut test (truncate temp) leaves the previous valid file intact.	CORE
FR-17	Leaderboard v2	data/leaderboard.json carries schema_version, offline: true, sessions, player_wins, crowd_wins, updated_at. Concurrent-safe via file lock.	CORE
FR-18	Local-only telemetry	Session events (session_start, round_complete, reset) appended to data/telemetry.jsonl with no PII; --export-telemetry writes a summary. No network egress anywhere.	EXT
FR-19	Backup/restore	make backup archives data/ + config; make restore verifies checksum and restores.	EXT
4.8 Assets, accessibility, packaging
ID	Requirement	Acceptance	Tier
FR-20	Original-asset lint	scripts/check_assets.sh / test greps data/*.json, assets/CREDITS.md, and asset filenames for a prohibited-names list (Riot-owned marks); any hit fails CI. Every asset has a CREDITS.md line.	CORE
FR-21	Accessibility	Full keyboard play, high-contrast mode, focus indicators, ≥ 14pt disclaimer, screen-reader labels on options. docs/a11y.md with checklist.	CORE
FR-22	Offline publish	dotnet publish -r <rid> --self-contained -p:PublishSingleFile=true produces one runnable artifact; a test launches it with networking disabled and runs --smoke.	CORE
FR-23	Installer script	scripts/install-booth.ps1 (Windows) and install-booth.sh (Linux) copy the publish output, create a data/ with default config, and register a shortcut.	EXT
4.9 Test plan v2 (additions)
Test	Asserts
FsCheck outcome properties	Idempotence, monotonicity, bounds
FSM legal/illegal transitions	Table-driven coverage of every edge
No-delay-without-token	Reflection/analyzer test
IPC drop mid-round	Degraded mode + reconnect
Atomic write under truncation	Previous file intact
Headless UI smoke	--smoke exits 0 offline
Original-asset lint	No prohibited names
--health status file	Correct 0/1 exit
4.10 Drift guardrails v2
Agent must refuse to: introduce randomness into outcomes, add any network layer, add Riot-derived names or art, exceed 4 call options, add progression, add a second outcome rule not in FR-8, or add a feature not tagged in this doc.

---

# Shared CI and guard updates

5. CI & guard updates (all projects)
5.1 Add scripts/check_enterprise.py
Extends check_provenance.py with structural checks. Exit non-zero on any miss:

Check	Rule
docs/adr/ has ≥ 3 .md files	NFR-18
docs/architecture.md, operations.md, provenance.md, a11y.md exist and are non-empty	NFR-18
.github/workflows/ci.yml exists and references lint, type, test, provenance	NFR-17
DEPENDENCIES.md, THIRD_PARTY_NOTICES.md, CHANGELOG.md, VERSION, LICENSE exist	NFR-22/23
.env.example exists and every key in it is referenced in config schema	NFR-1/2
docs/openapi.json exists and matches live schema (Cat 1/2)	FR-14 / FR-19
migrations/ has ≥ 1 file; schema_migrations referenced (Cat 1/2)	NFR-7
data/registry.json (Cat 1) or schema/trigger.schema.json (Cat 2) or data/calls.json design-source entries (Cat 3) exist	FR-1 / FR-1 / FR-9
out/ artifacts each contain dataset_sha256, model_sha256, code_version	NFR-14
audit_log chain verifies (audit verify exit 0)	NFR-19
.idea/, .junie/, docs/jetbrains-log.md present with tool: entry	evidence
assets/CREDITS.md covers every asset file (Cat 3)	FR-20
5.2 Makefile additions
makefile
enterprise:
	$(PYTHON) scripts/check_enterprise.py --root . --out $(OUT)

lint:
	ruff check src tests && ruff format --check src tests
	mypy --strict src/core src/service

coverage:
	pytest --cov=src/core --cov-fail-under=80

audit-verify:
	$(PYTHON) -m src.cli audit verify

backup:
	$(PYTHON) -m src.cli backup --out backups/

offline-bundle:
	$(PYTHON) -m src.cli bundle --out dist/offline/

gate: check-req lint coverage test demo provenance audit-verify enterprise check-log
	@echo "GATE PASSED — enterprise baseline satisfied"
.NET equivalents: dotnet format --verify-no-changes, dotnet test --collect:"XPlat Code Coverage" with a coverage threshold, dotnet publish in offline-bundle.

5.3 CI matrix
Job	Runs
lint	ruff / dotnet format, mypy / analyzers
test	unit + property, coverage gate
integration	adapter + service + SQLite migrations
contract	OpenAPI schema match (Cat 1/2)
golden	artifact byte-comparison
provenance	check_provenance.py
enterprise	check_enterprise.py
security	pip-audit / dotnet vulnerable, bandit / analyzers, gitleaks
package	Docker build + offline bundle / single-file publish
offline-smoke	run the packaged artifact with networking disabled, --smoke / make demo
6. Sequencing, risk, and what to demo
6.1 Build order (per project)
Foundation: NFR-1, 2, 3, 5, 6, 7 + FR data layer + migrations. Gate: service starts, /readyz green, checksum enforced.

Core: the deepened analytics FRs + property/determinism tests. Gate: determinism 100×, coverage ≥ 80%.

Service & contract: FastAPI/Rider host, OpenAPI, error envelope, tracing, health/metrics. Gate: contract test, load test within p95 budget.

Artifacts & audit: NFR-14 provenance block, hash-chained audit, audit verify. Gate: golden-file + audit chain.

UI: thin client, provenance-on-hover, a11y walkthrough, degradation. Gate: a11y checklist signed.

Hardening [EXT]: RBAC-lite, scheduling, import/export, i18n extraction, backup/restore, installer, telemetry.

Docs & video: ADRs, architecture, operations, methodology, 3-minute offline demo.

6.2 The three risks to manage
Scope risk. Three enterprise projects is a lot. Mitigation: the [CORE]/[EXT] split is the contract — do not let [EXT] block a gate, and do not let [CORE] grow. If time runs short, cut [EXT] features entirely rather than half-build them; a clean repo with fewer features beats a half-wired enterprise facade.

Drift risk. Enterprise vocabulary ("registry", "lifecycle", "audit") invites the agent to invent infrastructure. Mitigation: every NFR and FR above has a measurable acceptance; check_enterprise.py makes structural drift a failing exit code; the v1 anti-hallucination rules R1–R8 remain in force and are the first thing in .junie/guidelines.md.

Demo risk. A 3-minute video cannot show enterprise depth. Mitigation: the demo shows the [CORE] happy path with provenance visible on screen; the repo, CI badge, ADRs, and operations.md carry the enterprise story for judges who inspect the code.

6.3 What the 3-minute demo should actually show
Cold start of the packaged offline artifact (10 s) — proves NFR-13.

One core workflow end-to-end with a metric hover showing n=, dataset_id, model_sha256 (45 s) — proves R1 + NFR-14.

One INSUFFICIENT DATA case rendered as a badge (20 s) — proves R7.

make gate running green in a terminal, including provenance, audit-verify, enterprise (40 s) — proves the guardrails are real.

One audit verify walking the hash chain (20 s) — proves NFR-19.

Closing card: repo URL, CI badge, ADR count, coverage number (15 s).