using C9CommsClock.Core;
using C9CommsClock.Data;
using Microsoft.Extensions.Logging;

namespace C9CommsClock.Service;

public sealed class PlayerCrowdCoordinator : IAsyncDisposable
{
    private readonly object _sync = new();
    private readonly SemaphoreSlim _publishLock = new(1, 1);
    private readonly IPlayerIpcServer _server;
    private readonly CrowdVoteLedger _voteLedger = new();
    private readonly ILogger<PlayerCrowdCoordinator> _logger;
    private readonly string _datasetId;
    private readonly int _rowCount;
    private readonly bool _synthetic;
    private CancellationTokenSource? _lifetime;
    private IpcEnvelope? _latestState;
    private IpcEnvelope? _latestTally;
    private string? _sessionId;
    private FixtureState? _fixture;
    private RoundPhase _phase = RoundPhase.Idle;
    private bool _started;
    private bool _disposed;

    public PlayerCrowdCoordinator(
        IPlayerIpcServer server,
        ILogger<PlayerCrowdCoordinator> logger,
        string datasetId,
        int rowCount,
        bool synthetic)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(datasetId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowCount);
        _server = server;
        _logger = logger;
        _datasetId = datasetId;
        _rowCount = rowCount;
        _synthetic = synthetic;
        _server.EnvelopeReceived += OnEnvelopeReceivedAsync;
        _server.ConnectionStateChanged += OnConnectionStateChanged;
    }

    public void UpdateRoundState(FixtureState fixture, RoundPhase phase)
    {
        ArgumentNullException.ThrowIfNull(fixture);
        lock (_sync)
        {
            var fixtureChanged = _fixture is null || !string.Equals(_fixture.Id, fixture.Id, StringComparison.Ordinal);
            var roundStarted = phase == RoundPhase.ShowState && _phase != RoundPhase.ShowState;
            if (_sessionId is null || fixtureChanged || roundStarted)
            {
                _sessionId = Guid.NewGuid().ToString("N");
                _voteLedger.BeginRound(_sessionId, fixture.CallOptions);
            }

            _fixture = fixture;
            _phase = phase;
            _voteLedger.SetPhase(phase);
            _latestState = new IpcEnvelope(
                IpcEnvelope.CurrentProtocolVersion,
                new CrowdStateSnapshot(phase, fixture, _datasetId, _rowCount, _synthetic),
                null,
                null,
                _sessionId);
            _latestTally = CreateTallyEnvelope();
        }

        SchedulePublish();
    }

    public IReadOnlyList<VoteTally> CurrentTally => _voteLedger.GetTally();

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_started)
            {
                throw new InvalidOperationException("The player crowd coordinator has already been started.");
            }

            _started = true;
            _lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        }

        await _server.StartAsync(cancellationToken);
        await PublishLatestAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        CancellationTokenSource? lifetime;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            lifetime = _lifetime;
            _lifetime = null;
        }

        _server.EnvelopeReceived -= OnEnvelopeReceivedAsync;
        _server.ConnectionStateChanged -= OnConnectionStateChanged;
        lifetime?.Cancel();
        await _publishLock.WaitAsync();
        _publishLock.Release();
        await _server.DisposeAsync();
        lifetime?.Dispose();
    }

    private async Task OnEnvelopeReceivedAsync(IpcEnvelope envelope, CancellationToken cancellationToken)
    {
        if (envelope.Votes is null)
        {
            return;
        }

        var accepted = false;
        lock (_sync)
        {
            foreach (var callId in envelope.Votes)
            {
                accepted |= _voteLedger.TryRecordVote(envelope.SessionId, callId);
            }

            if (accepted)
            {
                _latestTally = CreateTallyEnvelope();
            }
        }

        if (accepted)
        {
            await PublishLatestAsync(cancellationToken);
        }
    }

    private void OnConnectionStateChanged(bool connected)
    {
        if (connected)
        {
            return;
        }

        lock (_sync)
        {
            if (_fixture is null || _sessionId is null)
            {
                return;
            }

            _voteLedger.ClearVotes();
            _latestTally = CreateTallyEnvelope();
        }

        SchedulePublish();
    }

    private IpcEnvelope CreateTallyEnvelope()
    {
        return new IpcEnvelope(
            IpcEnvelope.CurrentProtocolVersion,
            null,
            null,
            _voteLedger.GetTally(),
            _sessionId!);
    }

    private void SchedulePublish()
    {
        _ = PublishLatestSafelyAsync();
    }

    private async Task PublishLatestSafelyAsync()
    {
        try
        {
            CancellationToken cancellationToken;
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                cancellationToken = _lifetime?.Token ?? CancellationToken.None;
            }

            await PublishLatestAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            _logger.LogDebug(exception, "The latest player state could not be published to the crowd process.");
        }
    }

    private async Task PublishLatestAsync(CancellationToken cancellationToken)
    {
        await _publishLock.WaitAsync(cancellationToken);
        try
        {
            IpcEnvelope? state;
            IpcEnvelope? tally;
            lock (_sync)
            {
                state = _latestState;
                tally = _latestTally;
            }

            if (state is not null)
            {
                await _server.PublishAsync(state, cancellationToken);
            }

            if (tally is not null)
            {
                await _server.PublishAsync(tally, cancellationToken);
            }
        }
        finally
        {
            _publishLock.Release();
        }
    }
}