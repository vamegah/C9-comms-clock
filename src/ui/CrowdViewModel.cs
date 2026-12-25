using System.Collections.ObjectModel;
using Avalonia.Input;
using Avalonia.Threading;
using C9CommsClock.Core;
using C9CommsClock.Data;
using C9CommsClock.Service;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace C9CommsClock.UI;

public sealed record CrowdCallOptionItem(
    int Number,
    string CallId,
    int Count,
    string Percentage,
    IAsyncRelayCommand<string> VoteCommand)
{
    public string ScreenReaderName => $"Option {Number}: {CallId}";
}

public sealed class CrowdViewModel : ObservableObject
{
    private readonly ICrowdIpcClient _client;
    private readonly EnglishStrings _strings;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _applicationLifetime;
    private bool _isConnected;
    private FixtureState? _currentFixture;
    private RoundPhase? _currentPhase;
    private string? _sessionId;
    private string? _datasetId;
    private int _rowCount;
    private bool _synthetic;
    private IReadOnlyList<VoteTally> _tally = [];
    private bool _started;
    private bool _stopped;

    public CrowdViewModel(ICrowdIpcClient client, EnglishStrings strings)
    {
        _client = client;
        _strings = strings;
        VoteCommand = new AsyncRelayCommand<string>(VoteAsync, _ => CanVote);
        _client.EnvelopeReceived += OnEnvelopeReceivedAsync;
        _client.ConnectionStateChanged += OnConnectionStateChanged;
    }

    public ObservableCollection<CrowdCallOptionItem> CallOptions { get; } = [];

    public IAsyncRelayCommand<string> VoteCommand { get; }

    public string Title => _strings.CrowdTitle;

    public string StatusMessage => !IsConnected
        ? _strings.CrowdConnecting
        : CurrentFixture is null ? _strings.CrowdWaitingForState : _strings.CrowdConnected;

    public string VoteStatus => CanVote ? _strings.CrowdVoteOpen : _strings.CrowdVoteClosed;

    public string DatasetLabel => string.IsNullOrWhiteSpace(_datasetId)
        ? string.Empty
        : _synthetic
            ? $"{_strings.CrowdSyntheticLabel} | {_datasetId} | {_strings.CrowdRowCountLabel}={_rowCount}"
            : $"{_datasetId} | {_strings.CrowdRowCountLabel}={_rowCount}";

    public string VoteCountLabel => _strings.CrowdVoteCountLabel;

    public string VotePercentageLabel => _strings.CrowdVotePercentageLabel;

    public string MinuteDisplay => CurrentFixture is null
        ? string.Empty
        : $"{_strings.CrowdMinuteLabel}: {CurrentFixture.Minute}";

    public string GoldDifferenceDisplay => CurrentFixture is null
        ? string.Empty
        : $"{_strings.CrowdGoldDifferenceLabel}: {CurrentFixture.GoldDiff}";

    public string ObjectivesDisplay => CurrentFixture is null
        ? string.Empty
        : $"{_strings.CrowdObjectivesLabel}: {CurrentFixture.ObjectiveScoreUs} / {CurrentFixture.ObjectiveScoreThem}";

    public string AliveDisplay => CurrentFixture is null
        ? string.Empty
        : $"{_strings.CrowdAliveLabel}: {CurrentFixture.AliveUs} / {CurrentFixture.AliveThem}";

    public string MapZoneDisplay => CurrentFixture is null
        ? string.Empty
        : $"{_strings.CrowdMapZoneLabel}: {CurrentFixture.MapZone}";

    public FixtureState? CurrentFixture
    {
        get => _currentFixture;
        private set
        {
            if (SetProperty(ref _currentFixture, value))
            {
                RefreshCallOptions();
                OnPropertyChanged(nameof(StatusMessage));
                OnPropertyChanged(nameof(MinuteDisplay));
                OnPropertyChanged(nameof(GoldDifferenceDisplay));
                OnPropertyChanged(nameof(ObjectivesDisplay));
                OnPropertyChanged(nameof(AliveDisplay));
                OnPropertyChanged(nameof(MapZoneDisplay));
            }
        }
    }

    public RoundPhase? CurrentPhase
    {
        get => _currentPhase;
        private set
        {
            if (SetProperty(ref _currentPhase, value))
            {
                OnPropertyChanged(nameof(CanVote));
                OnPropertyChanged(nameof(VoteStatus));
                VoteCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (SetProperty(ref _isConnected, value))
            {
                OnPropertyChanged(nameof(CanVote));
                OnPropertyChanged(nameof(StatusMessage));
                OnPropertyChanged(nameof(VoteStatus));
                VoteCommand.NotifyCanExecuteChanged();
                if (!value)
                {
                    _tally = [];
                    RefreshCallOptions();
                }
            }
        }
    }

    public bool CanVote => IsConnected
        && CurrentPhase == RoundPhase.Decision
        && CurrentFixture is not null
        && !string.IsNullOrWhiteSpace(_sessionId);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_started)
        {
            throw new InvalidOperationException("The crowd view model has already been started.");
        }

        _started = true;
        _applicationLifetime = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, cancellationToken);
        await _client.StartAsync(_applicationLifetime.Token);
    }

    public bool HandleKey(Key key)
    {
        if (!CanVote)
        {
            return false;
        }

        var index = key switch
        {
            Key.D1 or Key.NumPad1 => 0,
            Key.D2 or Key.NumPad2 => 1,
            Key.D3 or Key.NumPad3 => 2,
            Key.D4 or Key.NumPad4 => 3,
            _ => -1
        };
        if (index < 0 || index >= CallOptions.Count)
        {
            return false;
        }

        VoteCommand.Execute(CallOptions[index].CallId);
        return true;
    }

    public async Task StopAsync()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        _lifetime.Cancel();
        _applicationLifetime?.Cancel();
        _client.EnvelopeReceived -= OnEnvelopeReceivedAsync;
        _client.ConnectionStateChanged -= OnConnectionStateChanged;
        await _client.DisposeAsync();
        _applicationLifetime?.Dispose();
        _lifetime.Dispose();
    }

    private async Task VoteAsync(string? callId)
    {
        if (!CanVote
            || callId is null
            || !CurrentFixture!.CallOptions.Contains(callId, StringComparer.Ordinal)
            || _sessionId is null)
        {
            return;
        }

        var vote = new IpcEnvelope(
            IpcEnvelope.CurrentProtocolVersion,
            null,
            new[] { callId },
            null,
            _sessionId);
        await _client.SendAsync(vote, _lifetime.Token);
    }

    private Task OnEnvelopeReceivedAsync(IpcEnvelope envelope, CancellationToken cancellationToken)
    {
        return DispatchAsync(() => ApplyEnvelope(envelope), cancellationToken);
    }

    private void OnConnectionStateChanged(bool connected)
    {
        _ = DispatchAsync(() => IsConnected = connected, _lifetime.Token);
    }

    private void ApplyEnvelope(IpcEnvelope envelope)
    {
        if (envelope.State is not null)
        {
            _datasetId = envelope.State.DatasetId;
            _rowCount = envelope.State.RowCount;
            _synthetic = envelope.State.Synthetic;
            OnPropertyChanged(nameof(DatasetLabel));
            if (!string.Equals(_sessionId, envelope.SessionId, StringComparison.Ordinal))
            {
                _tally = [];
                _sessionId = envelope.SessionId;
            }

            CurrentFixture = envelope.State.Fixture;
            CurrentPhase = envelope.State.Phase;
        }

        if (envelope.Tally is not null
            && string.Equals(_sessionId, envelope.SessionId, StringComparison.Ordinal)
            && CurrentFixture is not null
            && IsTallyForCurrentFixture(envelope.Tally, CurrentFixture))
        {
            _tally = envelope.Tally;
            RefreshCallOptions();
        }
    }

    private void RefreshCallOptions()
    {
        CallOptions.Clear();
        if (CurrentFixture is null)
        {
            return;
        }

        var tallies = _tally.ToDictionary(row => row.CallId, StringComparer.Ordinal);
        for (var index = 0; index < CurrentFixture.CallOptions.Count; index++)
        {
            var callId = CurrentFixture.CallOptions[index];
            tallies.TryGetValue(callId, out var tally);
            CallOptions.Add(new CrowdCallOptionItem(
                index + 1,
                callId,
                tally?.Count ?? 0,
                tally?.Percentage ?? "INSUFFICIENT DATA",
                VoteCommand));
        }
    }

    private static bool IsTallyForCurrentFixture(IReadOnlyList<VoteTally> tally, FixtureState fixture)
    {
        var callIds = fixture.CallOptions.ToHashSet(StringComparer.Ordinal);
        return tally.Count == callIds.Count
            && tally.All(row => callIds.Contains(row.CallId) && row.Count >= 0)
            && tally.Select(row => row.CallId).Distinct(StringComparer.Ordinal).Count() == callIds.Count;
    }

    private async Task DispatchAsync(Action action, CancellationToken cancellationToken)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
            return;
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellationRegistration = cancellationToken.Register(
            () => completion.TrySetCanceled(cancellationToken));
        Dispatcher.UIThread.Post(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                completion.TrySetCanceled(cancellationToken);
                return;
            }

            try
            {
                action();
                completion.TrySetResult();
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        });
        await completion.Task;
    }
}