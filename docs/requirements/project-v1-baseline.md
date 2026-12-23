# Preserved v1 project requirements

The following v1 project-specific requirements are retained as baseline detail only where they are not superseded by v2. If wording conflicts, v2 wins.

Document 3 — C9 CommsClock (Category 3: Event Mini Game)
3.1 One-line definition
A two-screen booth mini game in which a visitor is shown a frozen League game state and has 45 real seconds to lock in one coaching call; the game deterministically simulates the next three minutes and tells the player whether their call beat the data baseline — while a second screen lets the crowd vote on the same moment.

3.2 Non-goals (do not implement)
Any Riot champion, ability, item, or artwork recreation. All names, icons, and visuals must be original (hackathon requirement).

Online multiplayer, accounts, or cloud leaderboards.

Aim/target practice mechanics.

Any dependency on a network connection at the venue.

A roguelite progression system or meta-game.

Any claim that the outcome model is a real prediction — it is a game-design model and must be labeled as such.

3.3 Platform
Rider, .NET 8, C#. Engine: MonoGame or Avalonia — pick one and declare it in README.md. Must build to a single runnable output that works with Wi-Fi disabled.

3.4 Data contract
csharp
public record RoundState(
    string Id, int Minute, int GoldDiff,
    int ObjectiveScoreUs, int ObjectiveScoreThem,
    string MapZone,            // original names only
    int AliveUs, int AliveThem,
    string[] CallOptions,      // exactly 4, from calls.json
    bool Synthetic
);
States come from data/fixtures/states.json (bundled) or a local export derived from GRID fixtures. Header must carry synthetic and dataset_id.

3.5 Functional requirements
FR-1 — Round flow
Idle → ShowState (5s) → Decision (45s countdown) → Reveal (8s) → Next. If the player locks in early, skip to Reveal.

FR-2 — Call options
Exactly 4 options per state, loaded from data/calls.json. Option IDs map to outcome modifiers (FR-3). No option text may be generated at runtime.

FR-3 — Deterministic outcome model
data/parameters.json defines, per call ID, a modifier vector over four outcome dimensions:

json
{
  "CALL_FORCE_OBJECTIVE": {"gold_swing": 1.0, "objective_swing": 1.0, "risk": 1.4},
  "CALL_TRADE_SIDE":      {"gold_swing": 0.6, "objective_swing": 0.8, "risk": 0.7},
  "CALL_RESET_SCALE":     {"gold_swing": 0.2, "objective_swing": 0.3, "risk": 0.4},
  "CALL_BAIT_AND_COLLAPSE":{"gold_swing": 1.2, "objective_swing": 1.1, "risk": 1.9}
}
Each entry must include "source": "design" and a "rationale" string (R5). Outcome is computed by a pure function of (RoundState, call, parameters) — no randomness, no Random, no time seeds.
AC: Same state + same call → identical outcome across 100 runs.

FR-4 — Baseline comparison
For each state, baseline = the outcome of the call with the median modifier score in calls.json, computed offline and stored in the fixture. Reveal screen shows: YOUR CALL: <gold_swing> | BASELINE: <gold_swing> | BEAT BASELINE: YES/NO. The label "design model, not a prediction" must appear in ≥14pt text on the Reveal screen.

FR-5 — Crowd voting screen
Second window (--second-screen) shows the same state, the 4 options, and a live tally of crowd votes during the Decision phase. Votes are entered by the operator via keys 1–4; the screen shows counts and percentages only.

FR-6 — Pro vs. Crowd tally
Persistent local file data/leaderboard.json stores: total player runs, player wins (beat baseline), crowd wins. Second screen shows PRO <x> : <y> CROWD in large type, refreshed on each Reveal. Staff key R resets all counters after confirmation.

FR-7 — Offline guarantee
No HTTP calls anywhere. A test asserts that no HttpClient is instantiated on any code path.

FR-8 — Original assets
All art in assets/ must be original or CC0 with a CREDITS.md entry per file. A test/lint step greps for prohibited Riot-owned names in data/calls.json, data/states.json, and assets/CREDITS.md.

3.6 Drift guardrails for the AI agent
Must refuse to: introduce randomness into outcomes, add a network layer, add Riot-derived names or art, add more than 4 call options, add progression/unlocks, or add any scoring rule not in FR-3/FR-4.

3.7 Test plan
Test	Asserts
test_outcome_determinism	100 identical runs
test_four_calls	Every state has exactly 4 options
test_baseline_present	Every state has a stored baseline
test_no_http	No HttpClient on any path
test_original_names	Lint passes on calls/states/credits
test_reset_key	Reset zeroes leaderboard only after confirm
test_offline_run	Full session with networking disabled