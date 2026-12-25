# ADR-0004: Two-screen local IPC over named pipes

Status: ACCEPTED — approved by the project owner on 2026-12-24.

## Context

FR-12 and FR-13 require separate player and crowd processes to share round state, votes, tallies, and a session identifier while preserving venue-offline operation. The project already has a single .NET executable and a configured `IpcEndpoint`; loopback sockets were permitted by FR-12 but conflict with the stricter no-network-layer constraint.

## Decision

- Use a local named pipe, with the player process hosting the pipe and the crowd process connecting as a client.
- Launch the crowd process by running the same executable with `--crowd`; do not add another deployable or runtime package.
- Send newline-delimited UTF-8 JSON envelopes with `protocol_version: 1` and the top-level fields `state`, `votes`, `tally`, and `session_id`. Unused payload fields are JSON null.
- `state` contains the current FSM phase, validated fixture snapshot, and the validated `dataset_id`, `n` (row count), and `synthetic` metadata. The crowd screen displays the state fields and visibly labels synthetic data with its dataset ID and row count. `votes` is an array of newly selected call IDs. `tally` is a call-ID-sorted array of per-call count and percentage records; percentage strings use invariant `0.##%` formatting when votes exist and the literal `INSUFFICIENT DATA` when the total is zero. A new string session ID identifies each round and remains stable through reconnects.
- The crowd client retries indefinitely with exponential backoff starting at 250 ms, doubling to a 5-second cap, and resetting after a successful connection. When the crowd is absent, the player continues with zero crowd votes; both processes log `C9-IPC-001` on loss/degraded connection.
- FR-14's explicit protocol-mismatch message and `C9-IPC-002` behavior remain deferred as EXT.

## Consequences

- The IPC transport has no network socket or egress path and uses the existing endpoint configuration as the pipe name.
- The .NET named-pipe API documentation (Microsoft Learn, accessed 2026-12-24) states that Linux and macOS use Unix domain sockets for this API, and that `PipeOptions.CurrentUserOnly` restricts the server/client connection to the same user. The implementation applies that option to both endpoints. Sources: [named-pipe platform behavior](https://learn.microsoft.com/en-us/dotnet/standard/io/how-to-use-named-pipes-for-network-interprocess-communication) and [PipeOptions](https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.pipeoptions?view=net-8.0).
- The player remains authoritative for phase, accepted votes, and tallies; stale-session votes are not applied.
- Vote state is in-memory only in this phase; persistence and leaderboard behavior remain outside F4.