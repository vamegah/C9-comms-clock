using System.Threading.Channels;
using C9CommsClock.Adapter;
using C9CommsClock.Core;
using C9CommsClock.Data;
using C9CommsClock.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class NamedPipeIpcTests
{
    [Fact]
    public void ReconnectPolicyDoublesUntilTheApprovedFiveSecondCap()
    {
        var delays = new List<TimeSpan> { CrowdReconnectPolicy.InitialDelay };
        for (var index = 0; index < 8; index++)
        {
            delays.Add(CrowdReconnectPolicy.NextDelay(delays[^1]));
        }

        Assert.Equal(
            new[] { 250, 500, 1000, 2000, 4000, 5000, 5000, 5000, 5000 },
            delays.Select(delay => (int)delay.TotalMilliseconds));
        Assert.Equal(CrowdReconnectPolicy.MaximumDelay, CrowdReconnectPolicy.NextDelay(TimeSpan.MaxValue));
    }

    [Fact]
    public async Task BothPipeEndpointsLogTheDegradedConnectionCode()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var pipeName = $"c9-commsclock-{Guid.NewGuid():N}";
        var serverLogger = new RecordingLogger<NamedPipePlayerServer>();
        var clientLogger = new RecordingLogger<NamedPipeCrowdClient>();
        await using var server = new NamedPipePlayerServer(pipeName, serverLogger);
        await using var client = new NamedPipeCrowdClient(pipeName, clientLogger);

        await server.StartAsync(timeout.Token);
        await client.StartAsync(timeout.Token);

        Assert.Contains(serverLogger.Messages, message => message.Contains("C9-IPC-001", StringComparison.Ordinal));
        Assert.Contains(clientLogger.Messages, message => message.Contains("C9-IPC-001", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DuplicatePlayerPipeOwnerDegradesWithoutRetrySpin()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var pipeName = $"c9-commsclock-{Guid.NewGuid():N}";
        var duplicateLogger = new RecordingLogger<NamedPipePlayerServer>();
        await using var playerServer = new NamedPipePlayerServer(pipeName, NullLogger<NamedPipePlayerServer>.Instance);
        await using var duplicateServer = new NamedPipePlayerServer(pipeName, duplicateLogger);

        await playerServer.StartAsync(timeout.Token);
        await duplicateServer.StartAsync(timeout.Token);
        await Task.Delay(TimeSpan.FromMilliseconds(25), timeout.Token);

        Assert.False(duplicateServer.IsConnected);
        Assert.Single(duplicateLogger.Messages, message => message.Contains("pipe_unavailable", StringComparison.Ordinal));
    }
    [Fact]
    public async Task ServerRetainsStateUntilCrowdConnectsAndReceivesVotes()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var pipeName = $"c9-commsclock-{Guid.NewGuid():N}";
        await using var server = new NamedPipePlayerServer(pipeName, NullLogger<NamedPipePlayerServer>.Instance);
        await using var client = new NamedPipeCrowdClient(pipeName, NullLogger<NamedPipeCrowdClient>.Instance);
        var receivedState = new TaskCompletionSource<IpcEnvelope>(TaskCreationOptions.RunContinuationsAsynchronously);
        var receivedVote = new TaskCompletionSource<IpcEnvelope>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.EnvelopeReceived += (envelope, _) =>
        {
            if (envelope.State is not null)
            {
                receivedState.TrySetResult(envelope);
            }

            return Task.CompletedTask;
        };
        server.EnvelopeReceived += (envelope, _) =>
        {
            if (envelope.Votes is not null)
            {
                receivedVote.TrySetResult(envelope);
            }

            return Task.CompletedTask;
        };

        await server.StartAsync(timeout.Token);
        var stateEnvelope = CreateStateEnvelope("round-1", RoundPhase.Decision);
        await server.PublishAsync(stateEnvelope, timeout.Token);
        await client.StartAsync(timeout.Token);

        Assert.Equal(
            IpcEnvelope.Serialize(stateEnvelope),
            IpcEnvelope.Serialize(await receivedState.Task.WaitAsync(timeout.Token)));

        var voteEnvelope = new IpcEnvelope(
            IpcEnvelope.CurrentProtocolVersion,
            null,
            new[] { "CALL_FORCE_OBJECTIVE" },
            null,
            "round-1");
        await client.SendAsync(voteEnvelope, timeout.Token);

        Assert.Equal(
            IpcEnvelope.Serialize(voteEnvelope),
            IpcEnvelope.Serialize(await receivedVote.Task.WaitAsync(timeout.Token)));
    }

    [Fact]
    public async Task CrowdClientReconnectsAndReceivesLatestStateAfterPipeDrop()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var pipeName = $"c9-commsclock-{Guid.NewGuid():N}";
        var connectionStates = Channel.CreateUnbounded<bool>();
        var receivedStates = Channel.CreateUnbounded<string>();
        await using var client = new NamedPipeCrowdClient(pipeName, NullLogger<NamedPipeCrowdClient>.Instance);
        client.ConnectionStateChanged += connected => connectionStates.Writer.TryWrite(connected);
        client.EnvelopeReceived += (envelope, _) =>
        {
            if (envelope.State is not null)
            {
                receivedStates.Writer.TryWrite(envelope.SessionId);
            }

            return Task.CompletedTask;
        };

        var firstServer = new NamedPipePlayerServer(pipeName, NullLogger<NamedPipePlayerServer>.Instance);
        await firstServer.StartAsync(timeout.Token);
        await client.StartAsync(timeout.Token);
        Assert.True(await ReadConnectionStateAsync(connectionStates.Reader, timeout.Token));
        await firstServer.DisposeAsync();
        Assert.False(await ReadConnectionStateAsync(connectionStates.Reader, timeout.Token));

        await using var secondServer = new NamedPipePlayerServer(pipeName, NullLogger<NamedPipePlayerServer>.Instance);
        await secondServer.PublishAsync(CreateStateEnvelope("round-2", RoundPhase.ShowState), timeout.Token);
        await secondServer.StartAsync(timeout.Token);

        Assert.True(await ReadConnectionStateAsync(connectionStates.Reader, timeout.Token));
        Assert.Equal("round-2", await receivedStates.Reader.ReadAsync(timeout.Token));
    }

    [Fact]
    public async Task PlayerContinuesWithZeroVotesWhenCrowdDisconnectsAndReconnects()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var pipeName = $"c9-commsclock-{Guid.NewGuid():N}";
        var fixture = CreateFixture();
        var serverConnectionStates = Channel.CreateUnbounded<bool>();
        await using var server = new NamedPipePlayerServer(pipeName, NullLogger<NamedPipePlayerServer>.Instance);
        server.ConnectionStateChanged += connected => serverConnectionStates.Writer.TryWrite(connected);
        await using var coordinator = new PlayerCrowdCoordinator(
            server,
            NullLogger<PlayerCrowdCoordinator>.Instance,
            "c9-synthetic-2026",
            120,
            true);
        coordinator.UpdateRoundState(fixture, RoundPhase.Idle);
        await coordinator.StartAsync(timeout.Token);

        var firstClientMessages = Channel.CreateUnbounded<IpcEnvelope>();
        var firstConnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstClient = new NamedPipeCrowdClient(pipeName, NullLogger<NamedPipeCrowdClient>.Instance);
        firstClient.EnvelopeReceived += (envelope, _) =>
        {
            firstClientMessages.Writer.TryWrite(envelope);
            return Task.CompletedTask;
        };
        firstClient.ConnectionStateChanged += connected =>
        {
            if (connected)
            {
                firstConnected.TrySetResult();
            }
        };
        await firstClient.StartAsync(timeout.Token);
        await firstConnected.Task.WaitAsync(timeout.Token);
        Assert.True(await ReadConnectionStateAsync(serverConnectionStates.Reader, timeout.Token));

        coordinator.UpdateRoundState(fixture, RoundPhase.ShowState);
        coordinator.UpdateRoundState(fixture, RoundPhase.Decision);
        var decisionState = await ReadEnvelopeAsync(
            firstClientMessages.Reader,
            envelope => envelope.State?.Phase == RoundPhase.Decision,
            timeout.Token);
        var sessionId = decisionState.SessionId;
        Assert.True(await firstClient.SendAsync(
            new IpcEnvelope(
                IpcEnvelope.CurrentProtocolVersion,
                null,
                new[] { "CALL_FORCE_OBJECTIVE" },
                null,
                sessionId),
            timeout.Token));
        var votedTally = await ReadEnvelopeAsync(
            firstClientMessages.Reader,
            envelope => envelope.Tally?.Any(row => row.Count > 0) == true,
            timeout.Token);
        Assert.Equal(1, votedTally.Tally!.Single(row => row.CallId == "CALL_FORCE_OBJECTIVE").Count);

        await firstClient.DisposeAsync();
        Assert.False(await ReadConnectionStateAsync(serverConnectionStates.Reader, timeout.Token));
        coordinator.UpdateRoundState(fixture, RoundPhase.Reveal);

        var secondClientMessages = Channel.CreateUnbounded<IpcEnvelope>();
        var secondConnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var secondClient = new NamedPipeCrowdClient(pipeName, NullLogger<NamedPipeCrowdClient>.Instance);
        secondClient.EnvelopeReceived += (envelope, _) =>
        {
            secondClientMessages.Writer.TryWrite(envelope);
            return Task.CompletedTask;
        };
        secondClient.ConnectionStateChanged += connected =>
        {
            if (connected)
            {
                secondConnected.TrySetResult();
            }
        };
        await secondClient.StartAsync(timeout.Token);
        await secondConnected.Task.WaitAsync(timeout.Token);

        var revealState = await ReadEnvelopeAsync(
            secondClientMessages.Reader,
            envelope => envelope.State?.Phase == RoundPhase.Reveal,
            timeout.Token);
        var emptyTally = await ReadEnvelopeAsync(
            secondClientMessages.Reader,
            envelope => envelope.Tally is not null,
            timeout.Token);
        Assert.Equal(sessionId, revealState.SessionId);
        Assert.All(emptyTally.Tally!, row =>
        {
            Assert.Equal(0, row.Count);
            Assert.Equal("INSUFFICIENT DATA", row.Percentage);
        });
    }

    private static async Task<bool> ReadConnectionStateAsync(
        ChannelReader<bool> reader,
        CancellationToken cancellationToken)
    {
        while (await reader.ReadAsync(cancellationToken))
        {
            return true;
        }

        return false;
    }

    private static async Task<IpcEnvelope> ReadEnvelopeAsync(
        ChannelReader<IpcEnvelope> reader,
        Func<IpcEnvelope, bool> predicate,
        CancellationToken cancellationToken)
    {
        while (await reader.ReadAsync(cancellationToken) is { } envelope)
        {
            if (predicate(envelope))
            {
                return envelope;
            }
        }

        throw new EndOfStreamException("The IPC envelope stream ended before the expected message arrived.");
    }

    private static IpcEnvelope CreateStateEnvelope(string sessionId, RoundPhase phase)
    {
        var fixture = new FixtureState(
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
        return new IpcEnvelope(
            IpcEnvelope.CurrentProtocolVersion,
            new CrowdStateSnapshot(phase, fixture, "c9-synthetic-2026", 120, true),
            null,
            null,
            sessionId);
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

    private sealed class RecordingLogger<T> : Microsoft.Extensions.Logging.ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}