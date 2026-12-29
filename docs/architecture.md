# Architecture

## Runtime shape

`src/Program.cs` builds the .NET 8 generic host, applies `AppOptions`, performs dataset integrity checks and SQLite migrations, and starts either the Avalonia player window or the same executable's `--crowd` window. The desktop views are thin XAML; player/crowd behavior is in view models and round lifecycle services. Pure state transitions and scoring remain in `src/core/`.

```text
appsettings.json + C9_* environment + CLI
                   |
                   v
            Generic host / DI
              /          \
             v            v
 DatasetLoader       MigrationRunner / AuditWriter
      |                     |
      v                     v
 FixtureState       SQLite local store
      |
      v
 RoundController -> PlayerViewModel -> Avalonia player view
      |                    |
      |                    +-> LeaderboardStore -> atomic JSON + exclusive file lock
      v
 PlayerCrowdCoordinator -> player-hosted named pipe
                                |
                                v
                     --crowd process / CrowdViewModel
```

## Data and persistence

`DatasetLoader` validates manifest metadata and raw-byte checksums before exposing fixture state and design parameters. Foundation migrations and dataset-load audit rows use the embedded SQLite schema. Session recovery writes its JSON snapshot through `AtomicFileWriter`; F5 adds the same temp/flush/rename writer for health output and the aggregate `data/leaderboard.json`. Leaderboard updates use an exclusive local lock file around read-modify-write; the schema marker is `1.0.0`, `offline` is always true, and no player identity or per-player score is stored.

The leaderboard increments `sessions` at every completed Reveal, including a no-selection Reveal. `player_wins` increments only when a selected call beats the stored baseline; `crowd_wins` increments only when one call has a unique vote plurality and its deterministic score beats that baseline. A zero-vote or tied plurality does not count as a crowd win. The owner classifies these as operational event counters, not dataset-derived metrics; the currently validated `dataset_id` and `n` are shown separately with the state. These are aggregate booth counters, not a player-ranked or skill-rating system.

## Trust boundaries and offline behavior

- Configuration, fixture JSON, and local persisted files are external inputs; configuration and dataset boundaries validate their shapes before use.
- The player owns the local named-pipe server; the crowd process is the client. The protocol is the previously approved version-1 newline-delimited JSON envelope. F5 did not change it.
- The runtime source has no HTTP client; the named pipe is local IPC. No GRID endpoint, Riot API, credential, or external identity provider is configured.
- Runtime mutable state is under the configured data directory; the per-user booth install defaults it to its own writable `data` folder. Writes to JSON state publish complete files by same-directory temp write, flush, and rename.

## Decisions and limitations

- ADR-0004 records the accepted named-pipe two-screen design. ADR-0001–0003 remain proposals unless their status says otherwise; implementation does not silently convert them into accepted decisions.
- F5 is limited to FR-16/17/20/21/22 and the CORE Windows installer obligation in NFR-13. EXT FR-18/19/23 remains deferred.
- The current game still uses the old scenario model and has a substantial originality/resemblance risk. The operator-approved asset checker denylist covers only `Riot Games`, `League of Legends`, and `VALORANT`; it is not an exhaustive list of all Riot-owned characters, abilities, items, or maps.
- The mandatory legal notice is implemented, but no Riot endorsement or legal approval is claimed. Developer Portal applicability remains a human question for the hackathon organizers.
- The 45-second backend decision timer does not yet have a visible or screen-reader-announced countdown. The manual event-hardware accessibility checklist is still unsigned.
