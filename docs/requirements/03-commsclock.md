1. Scope and tiers
   Every requirement carries a tier tag.

Tier	Meaning
CORE	Must ship, must pass tests, must appear in the 3-minute demo if it is a visible feature.
EXT	Must exist in repo with tests and docs; may be absent from the demo video. Not allowed to block a phase gate.
Non-goals are not tiered. They are out of scope in every tier and every phase.

2. Non-goals (enforced; agent must refuse)
   Riot-owned champion, ability, item, or artwork recreation. All names, icons, and visuals are original.

Online multiplayer, accounts, cloud leaderboards.

Aim/target practice mechanics.

Any dependency on network access at the venue.

Roguelite progression or meta-game.

Any claim that the outcome model is a prediction. It is a design model and is labeled as such (FR-11).

Any randomness, clock, or entropy in the outcome path (FR-8).

More than four call options per state (FR-2 / fixture contract).

A second datastore beyond JSON files + SQLite (FR-10 storage).

Any cloud scheduler, external IdP, or secrets.

3. Platform and stack (fixed)
   Item	Value
   IDE	Rider (JetBrains); JetBrains Air + Junie for agent work
   Runtime	.NET 8
   UI	Avalonia 11.1.x + CommunityToolkit.Mvvm 8.3.x (MVVM)
   Host	Microsoft.Extensions.Hosting (generic host, DI, configuration, options)
   Logging	Serilog JSON → stdout + rotating file
   Persistence	JSON files (leaderboard, telemetry, fixtures) + Microsoft.Data.Sqlite 8.0.x for audit_log, sessions, schema_migrations
   Tests	xUnit 2.9.x, FsCheck 2.16.x, Avalonia.Headless.XUnit 11.1.x (UI slice only)
   CLI	Manual args parsing in Program.cs; no CLI framework dependency
   Secrets	None (see §12)
   No additional dependency without an entry in DEPENDENCIES.md (pinned version, license, CVE scan date).

4. Data layer
   4.1 Foundation dataset (approved)
   dataset_id = c9-synthetic-2026, seed = 20260101, projection commsclock, synthetic: true on every file and record. n = 120 states.

data/fixtures/states.json — header block plus states[]:

json
{
"dataset_id": "c9-synthetic-2026",
"schema_version": "1.0.0",
"generator_version": "1.0.0",
"generator_sha256": "<sha256 of scripts/generate_fixture.py>",
"seed": 20260101,
"synthetic": true,
"source": "generated",
"n": 120,
"created_at": "2026-01-14T00:00:00Z",
"model_sha256": "<canonical model hash, see §4.2>",
"formula_version": "1.0.0",
"states": [ /* see record schema below */ ]
}
State record schema (all fields required; extra="forbid"):

Field	Type / range	Rule
id	"S-####" string	unique
minute	int 0..45
gold_diff	int, signed	our gold − their gold
objective_score_us	int 0..3
objective_score_them	int 0..3
map_zone	enum of original names only: River, TopLane, BotLane, MidLane, BaseUs, BaseThem	no Riot-owned names anywhere
alive_us	int 1..5
alive_them	int 1..5
call_options	array of 4 call ids, ordered by call_id ascending	exactly 4
baseline	{ "value": float, "median_call": call_id }	precomputed (see §5.3)
scores	object: one float per call id in call_options	precomputed V values, 4 decimals
synthetic	bool	always true
4.2 Manifest and checksum convention
data/fixtures/manifest.json:

json
{
"files": [
{ "path": "states.json",      "sha256": "<...>", "row_count": 120, "schema_version": "1.0.0" },
{ "path": "../calls.json",    "sha256": "<...>", "row_count": 4   },
{ "path": "../parameters.json","sha256":"<...>", "row_count": 1   }
],
"dataset_id": "c9-synthetic-2026",
"generator_sha256": "<sha256 of scripts/generate_fixture.py>",
"seed": 20260101,
"synthetic": true,
"created_at": "2026-01-14T00:00:00Z"
}
Checksum convention

File checksums: sha256 over raw file bytes (no normalization, no pretty-print re-serialization).

model_sha256: sha256 over canonical JSON {"calls":[...sorted by id...],"parameters":{...sorted keys...},"formula_version":"1.0.0"}, serialized with separators=(",",":"), UTF-8, no BOM.

generator_sha256: sha256 of the raw scripts/generate_fixture.py bytes.

4.3 Generator contract
scripts/generate_fixture.py — committed, Python 3.11+, offline, deterministic.

Flags: --seed 20260101 --project commsclock --out data/fixtures/ --verify.

RNG: numpy.random.Generator(PCG64(seed)) only. No random module, no wall clock, no OS entropy, no network.

--verify: regenerate into a temp dir and byte-compare against the committed files; non-zero exit on any mismatch. Runs in CI job provenance.

Emits states.json, manifest.json, and updates calls.json / parameters.json checksums in the manifest. The generator also computes baseline.value, baseline.median_call, and scores using the §5 formulas — this is where the "formula" lives on the Python side. The C# runtime (FR-8) implements the same formula and must match; the parity test in FR-8 enforces agreement.

--project argument accepted so the same generator can be copied verbatim into the other repos (DR-0002).

4.4 Realism contract (tested)
tests/integration/test_fixture_realism.py asserts, against the committed fixture:

Every state has exactly 4 call_options.

baseline.value is the sorted-middle average (v2+v3)/2 of scores for the state's four calls.

baseline.median_call is the call whose V is closest to baseline.value.

For ≥ 3 of 4 calls per state, |V - baseline.value| > 1e-9 (baseline is non-trivial).

Outcome determinism in the generator: 100 runs of the formula on the same (state, call) yield identical hash.

No Riot-owned names appear anywhere in states.json, calls.json, parameters.json (scripts/check_assets.sh grep list).

manifest.json checksums match the committed files; --verify exits 0.

5. Approved design model
   5.1 Call options — data/calls.json (closed set of 4)
   Each entry: {"id", "gold_swing", "objective_swing", "risk", "source": "design", "rationale"}.

id	gold_swing	objective_swing	risk	rationale (verbatim)
CALL_FORCE_OBJECTIVE	1.0	1.0	1.4	"High reward objective contest; elevated risk reflects forced fight with enemy tempo."
CALL_TRADE_SIDE	0.6	0.8	0.7	"Lower-variance cross-map trade; moderate objective yield, low confrontation risk."
CALL_RESET_SCALE	0.2	0.3	0.4	"Low immediate yield, lowest risk; preserves resources for next objective window."
CALL_BAIT_AND_COLLAPSE	1.2	1.1	1.9	"Highest upside on a converted bait; highest risk if the bait is not taken."
The file is closed: any other call id is a C9-MODEL-002 violation.

5.2 data/parameters.json
Contains {"formula_version": "1.0.0", "clamp": {"gold_denominator": 5000, "objective_denominator": 3, "alive_denominator": 5, "minute_base": 20, "minute_span": 20}, "weights": {"gold": 0.6, "objective": 0.4, "risk": 0.3}, "risk_escalation": 0.5, "gold_escalation_alive": 0.5, "gold_escalation_minute": 0.25, "source": "design", "rationale": "..."}. Every numeric lives here so the formula is data, not code; changing it changes model_sha256 and therefore fails the manifest check until the fixture is regenerated.

5.3 Outcome formula — formula_version: "1.0.0"
Given a RoundState and a call (gold_swing, objective_swing, risk) and parameters above:

text
g = clamp(gold_diff / 5000,        -1, 1)
o = clamp((obj_us - obj_them) / 3, -1, 1)
a = clamp((alive_us - alive_them)/5, -1, 1)
m = clamp((minute - 20) / 20,       0, 1)

gold_eff = gold_swing      * (1 + 0.5*a) * (1 + 0.25*m)
obj_eff  = objective_swing * (1 + 0.5*o)
risk_eff = risk            * (1 + 0.5*max(0, -a))

V = 0.6*gold_eff + 0.4*obj_eff - 0.3*risk_eff
V is a pure function of (RoundState, call, parameters) — no Random, no clock, no I/O. Output is bounded in [-2.5, 3.0] (asserted, not assumed).

5.4 Baseline scoring
For each state, compute the four V values, sort ascending v1 ≤ v2 ≤ v3 ≤ v4:

text
baseline.value       = (v2 + v3) / 2
baseline.median_call = call with V closest to baseline.value
5.5 Tie rule
Player vs baseline: win iff V_player > baseline.value + 1e-9; matched iff |V_player - baseline.value| ≤ 1e-9; else loss. Only win increments the player-wins counter. Reveal renders BEAT BASELINE / MATCHED BASELINE / BELOW BASELINE.

Call display order when two V values are within 1e-9: lower risk_eff first, then call_id ordinal ascending. Deterministic; display only.

6. Functional requirements
   6.1 Foundation slice (first phase; the gate that unblocks dotnet build)
   FR-1 — Host, DI, configuration, ValidateOnStart [CORE]
   src/Program.cs — generic host, DI registration, IOptions<AppOptions> binding, ValidateOnStart.

src/appsettings.json — stack config file. A stray config/app.yaml is ignored and logged at Warn with event CONFIG_IGNORED.

src/Configuration/AppOptions.cs — strongly typed, data annotations, IValidateOptions<AppOptions>.

Precedence: appsettings.json → C9_* env vars → CLI flags; later wins.

Invalid config → exit 4, C9-CONFIG-006, field path printed, no stack trace.

.env.example at repo root lists exactly: C9_CONFIG_PATH, C9_DATA_DIR, C9_LOG_LEVEL, C9_KIOSK, C9_IPC_ENDPOINT, C9_SESSION_IDLE_SEC. Non-secret, reference only; no .env loader dependency.

AC: the seven items in the earlier FR-1 acceptance are all covered — build passes, --health writes a file, invalid-config exits 4 with C9-CONFIG-006, three precedence hops each tested, stray YAML warns, dotnet format --verify-no-changes passes, ValidateOnStart fires on invalid AppOptions.

FR-1A — Dataset layer [CORE] (new in v2.1)
Load data/fixtures/manifest.json. Missing → C9-DATA-003, exit 5.

Verify every file's sha256 against the manifest. Mismatch → C9-DATA-001, exit 5, refuse to serve.

Validate states.json schema (schema_version 1.0.0, synthetic: true, exactly 4 call options per state, all required fields present). Mismatch → C9-DATA-002, exit 5.

Validate every calls.json / parameters.json entry has source: "design" + non-empty rationale. Missing → C9-MODEL-002, exit 1. If calls.json or parameters.json is absent entirely → degraded mode, exit 0, design_params: not_configured (see §9).

Every state must have a baseline present. Missing → C9-DATA-004, exit 1.

Record the load in audit_log (action: "dataset_load", dataset_id, model_sha256).

FR-3 — Structured logging [CORE]
Serilog JSON to stdout + rotating file data/logs/commsclock-.log.

Every line has ts, level, event, session_id, state, code_version. No PII.

Log level from C9_LOG_LEVEL.

FR-4 — --health and --smoke [CORE]
--health writes data/health.json and exits 0 when no check is fail, 1 when any check is fail. Schema in §9.

--smoke runs one stub headless cycle Idle → ShowState → Decision → Reveal → Idle (stub state, 1-second decision timer) and exits 0. No FSM class, no outcome engine, no real fixtures required in Foundation.

--offline accepted and is a no-op in Foundation.

FR-9 — Design-parameter contract (validation only) [CORE]
Foundation scope is validation only (startup asserts every calls.json / parameters.json entry has source: "design" + non-empty rationale; missing → C9-MODEL-002, exit 1).

Runtime enforcement of "parameters as data" happens in FR-8 (the engine reads parameters from parameters.json, never hard-codes numeric literals).

FR-10 — Baseline precompute [CORE] (runtime form is FR-8; here it is the generator)
The generator (§4.3) writes baseline.value and baseline.median_call into every state offline.

Runtime never recomputes baselines. FR-1A validates presence; the FR-8 parity test (below) asserts the C# engine reproduces the stored baselines within 1e-9.

Foundation phase map — the Foundation gate passes when FR-1, FR-1A, FR-3, FR-4, FR-9 pass and the generator + realism tests (§4.4) pass. outcome_engine: not_configured is whitelisted in the health schema; no other not_configured is legal.

6.2 Core runtime (post-Foundation)
FR-2 — MVVM [CORE]
Avalonia + CommunityToolkit.Mvvm; views contain no logic; view models are unit-testable without the UI. UI slice.

FR-5 — Explicit FSM [CORE]
States Idle, ShowState, Decision, Reveal, Reset. Table-driven transitions with guards. Illegal transition throws InvalidTransitionError, is logged with C9-STATE-001, and recovery returns to Idle. Pure class, fully unit-tested.

FR-6 — Timers and cancellation [CORE]
All timers use CancellationToken. Skipping early cancels the decision timer. Shutdown cancels cleanly. A test asserts no Task.Delay without a token (reflection or analyzer).

FR-7 — Crash recovery [CORE]
On start, if data/session.lock exists and is stale, recover to Idle, log RECOVERED with C9-STATE-002, rotate the previous session file.

FR-8 — Deterministic outcome engine [CORE] (implements §5 formula in C#)
Pure function OutcomeEngine.Score(RoundState, callId, parameters) — exact §5.3 formula, reading all numerics from parameters.json.

No Random, no clock, no I/O. FsCheck properties: determinism (100 runs identical), monotonic decreasing in risk, gold term antisymmetric in gold_swing, output bounded [-2.5, 3.0], idempotence.

Parity test (the cross-implementation check): for every fixture state and every call, Math.Abs(C#_V - fixture.states[i].scores[callId]) <= 1e-9. Also baseline.value and baseline.median_call match.

If parity fails, the fixture and the C# engine are out of sync — fix the generator or the engine, never relax the tolerance.

FR-11 — Mandatory disclaimer [CORE]
Reveal screen renders "Design model, not a prediction" at ≥ 14 pt. String lives in locales/en.json; a11y test asserts presence and size. The label is not user-dismissible.

6.3 Two-screen booth (later phase)
FR-12 — Process split [CORE]
Player app and crowd app are separate processes. Shared local IPC (named pipe or loopback socket) carries {state, votes, tally, session_id} in a versioned envelope.

FR-13 — Resilient IPC [CORE]
Crowd reconnects on pipe drop with backoff. Player treats crowd absence as degraded (votes = 0) and continues; both log the event with C9-IPC-001. Test simulates a drop mid-round.

FR-14 — Protocol versioning [EXT]
Envelope carries protocol_version. Mismatch logs C9-IPC-002 and refuses to connect with a clear message.

FR-15 — Kiosk hardening [CORE]
--kiosk disables exit shortcuts except the staff chord. Auto-return to Idle after inactivity (C9_SESSION_IDLE_SEC). Staff reset R requires a confirm chord. No file dialogs.

6.4 Persistence (later phase)
FR-16 — Atomic writes [CORE]
All persistent files (leaderboard, telemetry, session files) written temp-then-rename (File.Move(tmp, dst, overwrite: true) after Flush(true)). A simulated power-cut test (truncate the temp) leaves the previous valid file intact.

FR-17 — Leaderboard v2 [CORE]
data/leaderboard.json carries schema_version, offline: true, sessions, player_wins, crowd_wins, updated_at. Concurrent-safe via file lock. Offline marker required by check_enterprise.py.

FR-18 — Local-only telemetry [EXT]
Session events (session_start, round_complete, reset) appended to data/telemetry.jsonl. No PII. --export-telemetry writes a summary. No network egress anywhere.

FR-19 — Backup and restore [EXT]
make backup archives data/ + config (no secrets); make restore verifies checksum and restores. SQLite backup uses the online backup API, not file copy.

6.5 Assets, accessibility, packaging (later phase)
FR-20 — Original-asset lint [CORE]
scripts/check_assets.sh and a test grep data/*.json, assets/CREDITS.md, and asset filenames for a prohibited-names list (Riot-owned marks). Any hit fails CI. Every asset file has a CREDITS.md entry.

FR-21 — Accessibility [CORE]
Full keyboard play, high-contrast mode, focus indicators, ≥ 14 pt disclaimer, screen-reader labels on options. docs/a11y.md with checklist and screenshots.

FR-22 — Offline publish [CORE]
dotnet publish -r <rid> --self-contained -p:PublishSingleFile=true produces one runnable artifact. A test launches it with networking disabled and runs --smoke.

FR-23 — Installer script [EXT]
scripts/install-booth.ps1 (Windows) and install-booth.sh (Linux) copy publish output, create data/ with default config, register a shortcut.

7. Error taxonomy (final)
   Code	Trigger	Boundary behavior
   C9-CONFIG-001	config file unreadable	exit 4, field path, no stack trace
   C9-CONFIG-006	schema validation failed	exit 4
   C9-MODEL-001	model file missing	degraded, exit 0, Reveal disabled
   C9-MODEL-002	model contract invalid (source/rationale missing, unknown call id, hash mismatch, parameter missing)	exit 1
   C9-DATA-001	dataset checksum mismatch	exit 5, refuse to serve
   C9-DATA-002	dataset schema mismatch	exit 5
   C9-DATA-003	fixture file missing	exit 5
   C9-DATA-004	baseline missing for a state	exit 1
   C9-STATE-001	illegal FSM transition	logged, recover to Idle, no crash
   C9-STATE-002	stale session lock recovered	logged, rotate session, no crash
   C9-IPC-001	crowd connection lost	degraded, votes = 0, reconnect backoff
   C9-IPC-002	protocol version mismatch	refuse connect, logged, no crash
   C9-STORAGE-001	atomic write failed	logged, previous file intact, banner
   C9-STORAGE-002	migration failed	exit 5
   C9-IO-001	generic IO at boundary	logged, banner, no crash
   Desktop boundary behavior: unhandled exceptions are caught at the host boundary, serialized to data/crash.json (ts, exception_type, message, code_version, session_id), logged, and the process exits 3. UI-thread exceptions surface as an in-app banner, never a dialog storm. No exception message is shown raw to a booth visitor — only the mapped C9-* code and a plain-language remediation string.

8. Exit codes
   Code	Meaning
   0	ok / ready / degraded
   1	unready (a readiness check failed)
   2	usage / bad CLI args
   3	fatal IO / crash boundary
   4	config invalid
   5	data integrity fatal
9. Readiness contract — --health
   --health writes data/health.json and exits 0 when no check is fail, 1 when any check is fail.

json
{
"status": "ready",
"generated_at": "2026-01-14T10:22:03Z",
"code_version": "<git sha>",
"config":  { "loaded": true, "source": "appsettings.json", "layer": "file" },
"model":   { "identity": "<model_sha256>", "formula_version": "1.0.0", "path": "data/calls.json" },
"dataset": { "dataset_id": "c9-synthetic-2026", "sha256": "<...>", "synthetic": true },
"checks": [
{ "id": "config",            "result": "pass" },
{ "id": "design_params",     "result": "pass" },
{ "id": "dataset_manifest",  "result": "pass" },
{ "id": "dataset_checksum",  "result": "pass" },
{ "id": "dataset_schema",    "result": "pass" },
{ "id": "baselines",         "result": "pass" },
{ "id": "sqlite_migrations", "result": "pass" },
{ "id": "outcome_engine",    "result": "not_configured" }
],
"reasons": []
}
result ∈ pass | fail | not_configured. status ∈ ready | degraded | unready.

Whitelist that shrinks per phase: outcome_engine: not_configured is legal from Foundation through FR-10; legal only in Foundation for design_params: not_configured (when calls.json/parameters.json are absent). After FR-8 lands, outcome_engine must be pass. The gate script asserts the whitelist matches the current phase.

9.1 Missing model vs corrupt dataset (NFR-21)
Condition	Check	status	exit
calls.json / parameters.json absent	design_params: not_configured	degraded	0 (app starts, Reveal disabled with reason shown)
entry missing source/rationale	design_params: fail	unready	1 (C9-MODEL-002)
unknown call id	design_params: fail	unready	1 (C9-MODEL-002)
dataset checksum mismatch	dataset_checksum: fail	unready	5 (C9-DATA-001)
dataset schema mismatch	dataset_schema: fail	unready	5 (C9-DATA-002)
fixture file missing	dataset_manifest: fail	unready	5 (C9-DATA-003)
baseline missing	baselines: fail	unready	1 (C9-DATA-004)
FR-8 not yet implemented	outcome_engine: not_configured	ready	0 (whitelisted)
10. Storage design — Microsoft.Data.Sqlite 8.0.x, no EF Core
Store: data/commsclock.db. Connection opens with PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;.

src/Data/Migrations/0001_init.sql (embedded resource):

sql
CREATE TABLE IF NOT EXISTS schema_migrations (
version     TEXT PRIMARY KEY,
applied_at  TEXT NOT NULL,
sha256      TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS sessions (
session_id   TEXT PRIMARY KEY,
started_at   TEXT NOT NULL,
ended_at     TEXT,
states_seen  INTEGER NOT NULL DEFAULT 0,
player_wins  INTEGER NOT NULL DEFAULT 0,
crowd_wins   INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS audit_log (
id              INTEGER PRIMARY KEY AUTOINCREMENT,
ts              TEXT NOT NULL,
actor           TEXT NOT NULL,
action          TEXT NOT NULL,
target          TEXT,
dataset_id      TEXT,
model_sha256    TEXT,
outcome         TEXT,
prev_hash       TEXT NOT NULL,
hash            TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_audit_ts ON audit_log(ts);
MigrationRunner — reads embedded *.sql in ordinal order, skips versions already in schema_migrations, applies each in a transaction, records (version, applied_at, sha256). Idempotent by construction. Wired into FR-1A (startup) and into --health (sqlite_migrations check).

Leaderboard and telemetry stay file-based (FR-17, FR-18); they are not in SQLite.

11. Dependencies — pinned
    Record each in DEPENDENCIES.md with license and CVE scan date at pin time. CI runs dotnet list package --vulnerable --include-transitive and records the date.

Package	Version line (pin exact patch in .csproj)	License	Purpose	Phase
Microsoft.Extensions.Hosting	8.0.x	MIT	host, DI, config, logging	Foundation
Microsoft.Extensions.Configuration.Json	8.0.x	MIT	appsettings.json provider	Foundation
Microsoft.Extensions.Options	8.0.x	MIT	IOptions<T> + ValidateOnStart	Foundation
Serilog	4.0.x	MIT	logging core	Foundation
Serilog.Extensions.Hosting	8.0.x	MIT	host integration	Foundation
Serilog.Sinks.File	6.0.x	MIT	rotating file sink	Foundation
Serilog.Formatting.Compact	3.0.x	MIT	JSON line format	Foundation
Microsoft.Data.Sqlite	8.0.x	MIT	audit + sessions store	Foundation
xunit	2.9.x	Apache-2.0	tests	Foundation
xunit.runner.visualstudio	2.8.x	Apache-2.0	test runner	Foundation
FsCheck	2.16.x	BSD-3-Clause	property tests	Foundation
FsCheck.Xunit	2.16.x	BSD-3-Clause	property tests	Foundation
Microsoft.NET.Test.Sdk	17.11.x	MIT	test host	Foundation
CommunityToolkit.Mvvm	8.3.x	MIT	MVVM	UI slice
Avalonia	11.1.x	MIT	UI	UI slice
Avalonia.Desktop	11.1.x	MIT	UI	UI slice
Avalonia.Themes.Fluent	11.1.x	MIT	UI	UI slice
Avalonia.Headless.XUnit	11.1.x	MIT	headless UI tests	UI slice
CLI parsing: no dependency; manual args parse in Program.cs. Do not add Avalonia, CommunityToolkit.Mvvm, or Avalonia.Headless.XUnit in the Foundation slice.

CI steps: dotnet format --verify-no-changes, nullable enabled, TreatWarningsAsErrors.

12. Secrets
    None. CommsClock is offline, single-machine, no network, no accounts, no API keys. C9_* env vars are non-secret configuration only. .env.example lists exactly the six keys in FR-1. Startup requires no secret. If a future phase ever needs one, it goes through C9_SECRET_* and a new decision record — nothing is invented in this document.

13. Drift guardrails (agent must refuse)
    Agent must refuse to: introduce randomness into outcomes, add any network layer, add Riot-derived names or art, exceed 4 call options, add progression/unlocks, add a second outcome rule not in §5.3, add a second datastore beyond JSON + SQLite, add a CLI framework dependency, add secrets, add any endpoint/UI surface not in this document, or add any feature not tagged with an FR or NFR.

If a requirement is ambiguous, stop and ask — do not choose a behavior.

14. Test plan (per FR)
    Test	Asserts	Phase
    Build_Passes	dotnet build exit 0	Foundation
    Health_WritesReadyFile	--health exit 0; 8 check ids present; no fail; not_configured only on whitelist	Foundation
    Health_CorruptChecksum	tampered states.json → exit 5, C9-DATA-001, status: unready	Foundation
    Health_MissingModel_Degraded	calls.json removed → exit 0, status: degraded	Foundation
    Config_Precedence	file < env < CLI, one test per hop	Foundation
    Config_Invalid_NoStackTrace	bad config → exit 4, C9-CONFIG-006, no stack frames in output	Foundation
    Config_StrayYamlWarns	config/app.yaml present → CONFIG_IGNORED logged, no behavior change	Foundation
    ValidateOnStart_Fires	invalid AppOptions triggers validation at startup	Foundation
    DesignParams_Contract	every calls.json entry has source: "design" + rationale; violation → C9-MODEL-002	Foundation
    Manifest_Verify	generate_fixture.py --verify exit 0	Foundation
    Migration_Idempotent	run MigrationRunner twice, no error, one row per version	Foundation
    Smoke_ExitsZero	--smoke exit 0 offline	Foundation
    Realism_Contract	§4.4 items 1–7	Foundation
    Formula_Deterministic (generator)	100 runs of V(state, call) → identical hash	Foundation
    Parity_CSharp_Generator	for every fixture state and call, C# V matches fixture scores[callId] within 1e-9; baseline.value/median_call match	FR-8
    Formula_Properties (FsCheck)	determinism, monotone decreasing in risk, antisymmetric gold term, bounded output	FR-8
    FSM_Transitions	legal and illegal transitions table-driven	FR-5
    NoDelayWithoutToken	reflection/analyzer	FR-6
    CrashRecovery_StaleLock	stale lock → RECOVERED, session rotated	FR-7
    IPC_Drop_MidRound	degraded mode, reconnect	FR-13
    AtomicWrite_Truncated	previous valid file intact	FR-16
    HeadlessSmoke	--smoke exit 0 offline	FR-22
    OriginalAssetLint	no prohibited names	FR-20
    A11y_Disclaimer_Size	disclaimer ≥ 14 pt	FR-11
15. Phase map and gate
    Phase	FRs	Gate
    F0 — Foundation	FR-1, FR-1A, FR-3, FR-4, FR-9 (validation only); generator + realism tests	dotnet build; dotnet test; --health ready with only outcome_engine: not_configured; --smoke exit 0; --verify exit 0; dotnet format --verify-no-changes
    F1 — Outcome engine	FR-8, FR-10 runtime parity	parity test passes; FsCheck properties pass; outcome_engine: pass
    F2 — FSM & lifecycle	FR-5, FR-6, FR-7	FSM table test; no-delay-without-token; crash recovery test
    F3 — UI	FR-2, FR-11, FR-15	MVVM tests; disclaimer a11y; kiosk test
    F4 — Two-screen	FR-12, FR-13, FR-14	IPC drop/reconnect; protocol version test
    F5 — Persistence & packaging	FR-16, FR-17, FR-18, FR-19, FR-20, FR-21, FR-22, FR-23	atomic write; leaderboard; telemetry; backup; asset lint; a11y; offline publish + smoke; installer
    Each phase gate is make gate (see repo Makefile): check-req → lint → type → test → demo → provenance → enterprise → audit-verify → check-log. The gate's --health assertion must use the phase whitelist in §9.

16. Definition of Done (whole project)
    make gate passes.

outcome_engine: pass in data/health.json on the final phase.

Coverage ≥ 80% on src/Core; dotnet format --verify-no-changes clean; nullable enabled; warnings as errors.

audit_log hash chain verifies (audit verify exit 0).

Offline single-file publish runs with networking disabled and passes --smoke.

docs/operations.md lets a stranger start, back up, and restore.

3-minute demo video recorded against the offline build.

.idea/, .junie/, docs/jetbrains-log.md committed with at least one tool: entry.

