using System.Text.Json;
using C9CommsClock.Core;
using C9CommsClock.Data;
using C9CommsClock.Service;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class IpcEnvelopeTests
{
    [Fact]
    public void SerializeUsesApprovedVersionOneEnvelopeAndStateShape()
    {
        var envelope = new IpcEnvelope(
            IpcEnvelope.CurrentProtocolVersion,
            new CrowdStateSnapshot(RoundPhase.Decision, CreateFixture(), "c9-synthetic-2026", 120, true),
            null,
            null,
            "round-1");

        using var document = JsonDocument.Parse(IpcEnvelope.Serialize(envelope));
        var root = document.RootElement;

        Assert.Equal(
            new[] { "protocol_version", "state", "votes", "tally", "session_id" },
            root.EnumerateObject().Select(property => property.Name));
        Assert.Equal(1, root.GetProperty("protocol_version").GetInt32());
        Assert.Equal("round-1", root.GetProperty("session_id").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("votes").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("tally").ValueKind);

        var state = root.GetProperty("state");
        Assert.Equal("Decision", state.GetProperty("phase").GetString());
        Assert.Equal("S-0001", state.GetProperty("fixture").GetProperty("id").GetString());
        Assert.Equal(24, state.GetProperty("fixture").GetProperty("minute").GetInt32());
        Assert.Equal(2, state.GetProperty("fixture").GetProperty("objective_score_them").GetInt32());
        Assert.Equal("c9-synthetic-2026", state.GetProperty("dataset_id").GetString());
        Assert.Equal(120, state.GetProperty("n").GetInt32());
        Assert.True(state.GetProperty("synthetic").GetBoolean());
    }

    [Fact]
    public void VoteLedgerRejectsVotesOutsideDecisionAndFromStaleOrUnknownCalls()
    {
        var ledger = new CrowdVoteLedger();
        var callIds = new[] { "CALL_FORCE_OBJECTIVE", "CALL_RESET_SCALE" };
        ledger.BeginRound("round-1", callIds);

        Assert.False(ledger.TryRecordVote("round-1", callIds[0]));
        ledger.SetPhase(RoundPhase.Decision);

        Assert.False(ledger.TryRecordVote("old-round", callIds[0]));
        Assert.False(ledger.TryRecordVote("round-1", "CALL_UNKNOWN"));
        Assert.True(ledger.TryRecordVote("round-1", callIds[0]));

        ledger.SetPhase(RoundPhase.Reveal);
        Assert.False(ledger.TryRecordVote("round-1", callIds[1]));
        Assert.Equal(1, ledger.GetTally().Single(row => row.CallId == callIds[0]).Count);
    }

    [Fact]
    public void VoteLedgerSortsTallyAndReportsInsufficientDataUntilVotesExist()
    {
        var ledger = new CrowdVoteLedger();
        ledger.BeginRound(
            "round-1",
            new[] { "CALL_TRADE_SIDE", "CALL_RESET_SCALE", "CALL_FORCE_OBJECTIVE" });

        var emptyTally = ledger.GetTally();
        Assert.Equal(
            new[] { "CALL_FORCE_OBJECTIVE", "CALL_RESET_SCALE", "CALL_TRADE_SIDE" },
            emptyTally.Select(row => row.CallId));
        Assert.All(emptyTally, row =>
        {
            Assert.Equal(0, row.Count);
            Assert.Equal("INSUFFICIENT DATA", row.Percentage);
        });

        ledger.SetPhase(RoundPhase.Decision);
        Assert.True(ledger.TryRecordVote("round-1", "CALL_FORCE_OBJECTIVE"));
        Assert.True(ledger.TryRecordVote("round-1", "CALL_TRADE_SIDE"));
        Assert.True(ledger.TryRecordVote("round-1", "CALL_TRADE_SIDE"));

        var tally = ledger.GetTally();
        Assert.Equal(
            new[] { "CALL_FORCE_OBJECTIVE", "CALL_RESET_SCALE", "CALL_TRADE_SIDE" },
            tally.Select(row => row.CallId));
        Assert.Equal(new[] { 1, 0, 2 }, tally.Select(row => row.Count));
        Assert.Equal(new[] { "33.33%", "0%", "66.67%" }, tally.Select(row => row.Percentage));
    }

    [Fact]
    public void EnvelopeValidationRejectsMalformedVoteAndUnexpectedDirections()
    {
        var validVote = new IpcEnvelope(
            IpcEnvelope.CurrentProtocolVersion,
            null,
            new[] { "CALL_FORCE_OBJECTIVE" },
            null,
            "round-1");

        Assert.True(validVote.IsValidCrowdVote());
        Assert.False((validVote with { Votes = new[] { "CALL_FORCE_OBJECTIVE", "CALL_RESET_SCALE" } }).IsValidCrowdVote());
        Assert.False((validVote with { SessionId = " " }).IsValidCrowdVote());
        Assert.False((validVote with
        {
            State = new CrowdStateSnapshot(RoundPhase.Decision, CreateFixture(), "c9-synthetic-2026", 120, true)
        }).IsValidCrowdVote());
    }

    [Fact]
    public void EnvelopeValidationAcceptsApprovedStateAndTallyShapes()
    {
        var state = new IpcEnvelope(
            IpcEnvelope.CurrentProtocolVersion,
            new CrowdStateSnapshot(RoundPhase.Decision, CreateFixture(), "c9-synthetic-2026", 120, true),
            null,
            null,
            "round-1");
        var tally = new IpcEnvelope(
            IpcEnvelope.CurrentProtocolVersion,
            null,
            null,
            new[]
            {
                new VoteTally("CALL_BAIT_AND_COLLAPSE", 0, "INSUFFICIENT DATA"),
                new VoteTally("CALL_FORCE_OBJECTIVE", 0, "INSUFFICIENT DATA"),
                new VoteTally("CALL_RESET_SCALE", 0, "INSUFFICIENT DATA"),
                new VoteTally("CALL_TRADE_SIDE", 0, "INSUFFICIENT DATA")
            },
            "round-1");
        var rows = tally.Tally!;

        Assert.True(state.IsValidPlayerMessage());
        Assert.True(tally.IsValidPlayerMessage());
        Assert.False((tally with { Tally = new[] { rows[0], rows[0], rows[2], rows[3] } }).IsValidPlayerMessage());
        Assert.False((state with { State = state.State! with { RowCount = 0 } }).IsValidPlayerMessage());
        Assert.False((state with { State = state.State! with { Synthetic = false } }).IsValidPlayerMessage());
    }

    private static FixtureState CreateFixture()
    {
        return new FixtureState(
            "S-0001",
            24,
            -1800,
            1,
            2,
            "River",
            4,
            3,
            new[] { "CALL_BAIT_AND_COLLAPSE", "CALL_FORCE_OBJECTIVE", "CALL_RESET_SCALE", "CALL_TRADE_SIDE" },
            new FixtureBaseline(0.2413, "CALL_TRADE_SIDE"),
            new Dictionary<string, double>(),
            true);
    }
}