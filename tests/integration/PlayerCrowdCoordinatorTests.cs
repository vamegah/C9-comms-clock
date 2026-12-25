using System.Collections.Concurrent;
using C9CommsClock.Core;
using C9CommsClock.Data;
using C9CommsClock.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class PlayerCrowdCoordinatorTests
{
    [Fact]
    public async Task CoordinatorRejectsOldAndOutOfPhaseVotesAndClearsTallyOnDisconnect()
    {
        var server = new FakePlayerIpcServer();
        await using var coordinator = new PlayerCrowdCoordinator(
            server,
            NullLogger<PlayerCrowdCoordinator>.Instance,
            "c9-synthetic-2026",
            120,
            true);
        var fixture = CreateFixture();
        coordinator.UpdateRoundState(fixture, RoundPhase.Idle);
        await coordinator.StartAsync(CancellationToken.None);
        var noCrowdTally = server.Published.Last(envelope => envelope.Tally is not null).Tally!;
        Assert.All(noCrowdTally, row =>
        {
            Assert.Equal(0, row.Count);
            Assert.Equal("INSUFFICIENT DATA", row.Percentage);
        });

        var idleSessionId = server.Published.Last(envelope => envelope.State is not null).SessionId;

        coordinator.UpdateRoundState(fixture, RoundPhase.ShowState);
        var roundSessionId = server.Published.Last(envelope => envelope.State is not null).SessionId;
        Assert.NotEqual(idleSessionId, roundSessionId);

        await server.ReceiveAsync(CreateVote("CALL_FORCE_OBJECTIVE", roundSessionId));
        coordinator.UpdateRoundState(fixture, RoundPhase.Decision);
        await server.ReceiveAsync(CreateVote("CALL_FORCE_OBJECTIVE", idleSessionId));
        await server.ReceiveAsync(CreateVote("CALL_FORCE_OBJECTIVE", roundSessionId));

        var voteTally = server.Published.Last(envelope => envelope.Tally is not null).Tally!;
        Assert.Equal(1, voteTally.Single(row => row.CallId == "CALL_FORCE_OBJECTIVE").Count);

        server.SetConnection(false);
        var emptyTally = server.Published.Last(envelope => envelope.Tally is not null).Tally!;
        Assert.All(emptyTally, row =>
        {
            Assert.Equal(0, row.Count);
            Assert.Equal("INSUFFICIENT DATA", row.Percentage);
        });
    }

    private static IpcEnvelope CreateVote(string callId, string sessionId)
    {
        return new IpcEnvelope(IpcEnvelope.CurrentProtocolVersion, null, new[] { callId }, null, sessionId);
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

    private sealed class FakePlayerIpcServer : IPlayerIpcServer
    {
        private readonly ConcurrentQueue<IpcEnvelope> _published = new();

        public IReadOnlyCollection<IpcEnvelope> Published => _published.ToArray();

        public bool IsConnected { get; private set; }

        public event Func<IpcEnvelope, CancellationToken, Task>? EnvelopeReceived;

        public event Action<bool>? ConnectionStateChanged;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task PublishAsync(IpcEnvelope envelope, CancellationToken cancellationToken)
        {
            _published.Enqueue(envelope);
            return Task.CompletedTask;
        }

        public async Task ReceiveAsync(IpcEnvelope envelope)
        {
            var handlers = EnvelopeReceived;
            if (handlers is null)
            {
                return;
            }

            foreach (var handler in handlers.GetInvocationList().Cast<Func<IpcEnvelope, CancellationToken, Task>>())
            {
                await handler(envelope, CancellationToken.None);
            }
        }

        public void SetConnection(bool connected)
        {
            IsConnected = connected;
            ConnectionStateChanged?.Invoke(connected);
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }
}