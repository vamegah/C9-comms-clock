using System.Collections.ObjectModel;
using Avalonia.Input;
using C9CommsClock.Configuration;
using C9CommsClock.Core;
using C9CommsClock.Data;
using C9CommsClock.Service;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace C9CommsClock.UI;

public enum PlayerInputResult
{
    Unhandled,
    Handled,
    Exit
}

public sealed record CallOptionItem(string Id, IRelayCommand<string> Command, double FontSize, string ScreenReaderName);

public sealed class PlayerViewModel : ObservableObject
{
    private readonly object _sync = new();
    private readonly DatasetLoadResult _dataset;
    private readonly AppOptions _options;
    private readonly EnglishStrings _strings;
    private readonly RoundController _roundController;
    private readonly IRoundTimer _timer;
    private readonly PlayerCrowdCoordinator? _crowdCoordinator;
    private readonly LeaderboardStore? _leaderboardStore;
    private CancellationTokenSource? _roundCancellation;
    private Task? _roundTask;
    private CancellationTokenSource? _inactivityCancellation;
    private Task? _inactivityTask;
    private int _fixtureIndex;
    private bool _isResetConfirmationPending;
    private bool _isKioskExitRequested;
    private bool _isShutdown;
    private bool _roundStatisticsRecorded;
    private bool _isHighContrast;
    private double _textScale = 1;
    private RoundPhase _currentPhase;
    private FixtureState _currentFixture;
    private string? _selectedCallId;
    private string? _resultMessage;
    private string? _storageErrorMessage;

    public PlayerViewModel(
        DatasetLoadResult dataset,
        AppOptions options,
        EnglishStrings strings,
        RoundController roundController,
        IRoundTimer timer,
        PlayerCrowdCoordinator? crowdCoordinator = null,
        LeaderboardStore? leaderboardStore = null)
    {
        if (dataset.States.Count == 0)
        {
            throw new ArgumentException("The validated fixture must contain at least one state.", nameof(dataset));
        }

        _dataset = dataset;
        _options = options;
        _strings = strings;
        _roundController = roundController;
        _timer = timer;
        _crowdCoordinator = crowdCoordinator;
        _leaderboardStore = leaderboardStore;
        _currentPhase = roundController.CurrentState;
        _currentFixture = dataset.States[0];
        DatasetLabel = dataset.Synthetic
            ? $"SYNTHETIC | {dataset.DatasetId} | n={dataset.RowCount}"
            : $"{dataset.DatasetId} | n={dataset.RowCount}";
        RevealDisclaimer = strings.RevealDisclaimer;
        RiotLegalNotice = strings.RiotLegalNotice;
        AboutLegalHeading = strings.AboutLegalHeading;
        ModelUnavailableMessage = dataset.ModelConfigured ? string.Empty : strings.ModelUnavailable;

        StartRoundCommand = new AsyncRelayCommand(StartRoundAsync, () => CanStartRound);
        SelectCallCommand = new RelayCommand<string>(SelectCall, _ => CanSelectCall);
        ConfirmResetCommand = new AsyncRelayCommand(ConfirmResetAsync);
        ToggleHighContrastCommand = new RelayCommand(ToggleHighContrast);
        IncreaseTextSizeCommand = new RelayCommand(IncreaseTextSize);
        DecreaseTextSizeCommand = new RelayCommand(DecreaseTextSize);
        PopulateCallOptions();
        _roundController.StateChanged += OnRoundStateChanged;
        _crowdCoordinator?.UpdateRoundState(_currentFixture, _currentPhase);
    }

    public ObservableCollection<CallOptionItem> CallOptions { get; } = [];

    public IAsyncRelayCommand StartRoundCommand { get; }

    public IRelayCommand<string> SelectCallCommand { get; }

    public IAsyncRelayCommand ConfirmResetCommand { get; }

    public IRelayCommand ToggleHighContrastCommand { get; }

    public IRelayCommand IncreaseTextSizeCommand { get; }

    public IRelayCommand DecreaseTextSizeCommand { get; }

    public string DatasetLabel { get; }

    public string ObjectivesDisplay => $"{CurrentFixture.ObjectiveScoreUs} / {CurrentFixture.ObjectiveScoreThem}";

    public string AliveDisplay => $"{CurrentFixture.AliveUs} / {CurrentFixture.AliveThem}";

    public string RevealDisclaimer { get; }

    public string RiotLegalNotice { get; }

    public string AboutLegalHeading { get; }

    public string ModelUnavailableMessage { get; }

    public string NoCallSelectedMessage => _strings.NoCallSelected;

    public string HighContrastLabel => _strings.HighContrastLabel;

    public string HighContrastToggleText => string.Format(
        System.Globalization.CultureInfo.InvariantCulture,
        _strings.HighContrastToggleFormat,
        HighContrastLabel,
        IsHighContrast ? _strings.HighContrastEnabled : _strings.HighContrastDisabled);

    public string HighContrastAutomationName => HighContrastToggleText;

    public string DecreaseTextSizeLabel => _strings.DecreaseTextSizeLabel;

    public string IncreaseTextSizeLabel => _strings.IncreaseTextSizeLabel;

    public string DecreaseTextSizeButtonText => _strings.DecreaseTextSizeButtonText;

    public string IncreaseTextSizeButtonText => _strings.IncreaseTextSizeButtonText;

    public string TextScaleDisplay => string.Format(
        System.Globalization.CultureInfo.InvariantCulture,
        _strings.TextScaleFormat,
        (int)Math.Round(TextScale * 100));

    public string? StorageErrorMessage
    {
        get => _storageErrorMessage;
        private set
        {
            if (SetProperty(ref _storageErrorMessage, value))
            {
                OnPropertyChanged(nameof(HasStorageError));
            }
        }
    }

    public bool HasStorageError => !string.IsNullOrWhiteSpace(StorageErrorMessage);

    public bool ModelConfigured => _dataset.ModelConfigured && _dataset.OutcomeParameters is not null;

    public bool IsModelUnavailable => !ModelConfigured;

    public bool IsKiosk => _options.Kiosk;

    public bool IsHighContrast
    {
        get => _isHighContrast;
        set
        {
            if (SetProperty(ref _isHighContrast, value))
            {
                OnPropertyChanged(nameof(HighContrastToggleText));
                OnPropertyChanged(nameof(HighContrastAutomationName));
            }
        }
    }

    public double TextScale
    {
        get => _textScale;
        private set
        {
            if (SetProperty(ref _textScale, value))
            {
                OnPropertyChanged(nameof(TextScaleDisplay));
                PopulateCallOptions();
            }
        }
    }

    public bool IsKioskExitRequested => _isKioskExitRequested;

    public bool ShouldCancelWindowClose => IsKiosk && !_isKioskExitRequested;

    public bool IsIdle => CurrentPhase == RoundPhase.Idle;

    public bool IsShowState => CurrentPhase == RoundPhase.ShowState;

    public bool IsDecision => CurrentPhase == RoundPhase.Decision;

    public bool IsReveal => CurrentPhase == RoundPhase.Reveal;

    public bool CanStartRound => ModelConfigured
        && CurrentPhase == RoundPhase.Idle
        && _roundTask is null
        && !_isResetConfirmationPending
        && !_isShutdown;

    public bool CanSelectCall => ModelConfigured
        && CurrentPhase == RoundPhase.Decision
        && _roundTask is not null
        && !_isResetConfirmationPending
        && !_isShutdown;

    public bool IsResetConfirmationPending
    {
        get => _isResetConfirmationPending;
        private set
        {
            if (SetProperty(ref _isResetConfirmationPending, value))
            {
                OnPropertyChanged(nameof(CanStartRound));
                StartRoundCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public RoundPhase CurrentPhase
    {
        get => _currentPhase;
        private set
        {
            if (SetProperty(ref _currentPhase, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(IsShowState));
                OnPropertyChanged(nameof(IsDecision));
                OnPropertyChanged(nameof(IsReveal));
                RefreshCommands();
                _crowdCoordinator?.UpdateRoundState(CurrentFixture, value);
            }
        }
    }

    public FixtureState CurrentFixture
    {
        get => _currentFixture;
        private set
        {
            if (SetProperty(ref _currentFixture, value))
            {
                OnPropertyChanged(nameof(ObjectivesDisplay));
                OnPropertyChanged(nameof(AliveDisplay));
                PopulateCallOptions();
                _crowdCoordinator?.UpdateRoundState(value, CurrentPhase);
            }
        }
    }

    public string? SelectedCallId
    {
        get => _selectedCallId;
        private set => SetProperty(ref _selectedCallId, value);
    }

    public string? ResultMessage
    {
        get => _resultMessage;
        private set => SetProperty(ref _resultMessage, value);
    }

    public string ResetPrompt => "Press Ctrl+Alt+Shift+R to confirm reset.";

    public PlayerInputResult HandleKey(Key key, KeyModifiers modifiers)
    {
        RegisterActivity();

        if (IsResetConfirmationPending)
        {
            var confirmsReset = key == Key.R && modifiers == StaffChordModifiers;
            IsResetConfirmationPending = false;
            if (confirmsReset)
            {
                ConfirmResetCommand.Execute(null);
            }

            return PlayerInputResult.Handled;
        }

        if (key == Key.R && modifiers == KeyModifiers.None)
        {
            IsResetConfirmationPending = true;
            return PlayerInputResult.Handled;
        }

        if (IsKiosk && key == Key.Q && modifiers == StaffChordModifiers)
        {
            _isKioskExitRequested = true;
            OnPropertyChanged(nameof(IsKioskExitRequested));
            OnPropertyChanged(nameof(ShouldCancelWindowClose));
            return PlayerInputResult.Exit;
        }

        if (key == Key.Enter && CanStartRound)
        {
            StartRoundCommand.Execute(null);
            return PlayerInputResult.Handled;
        }

        return PlayerInputResult.Unhandled;
    }

    public void RegisterActivity()
    {
        CancellationTokenSource cancellation;
        lock (_sync)
        {
            if (_isShutdown)
            {
                return;
            }

            _inactivityCancellation?.Cancel();
            cancellation = new CancellationTokenSource();
            _inactivityCancellation = cancellation;
        }

        var task = MonitorInactivityAsync(cancellation);
        lock (_sync)
        {
            if (ReferenceEquals(_inactivityCancellation, cancellation))
            {
                _inactivityTask = task;
            }
        }
    }

    public async Task ConfirmResetAsync()
    {
        var fixtureBeforeReset = CurrentFixture;
        IsResetConfirmationPending = false;
        await CancelCurrentRoundAsync();
        try
        {
            _leaderboardStore?.Reset();
            StorageErrorMessage = null;
        }
        catch (AtomicWriteException)
        {
            StorageErrorMessage = _strings.StorageWriteFailed;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            StorageErrorMessage = _strings.LeaderboardUnavailable;
        }

        var fixtureIndexBeforeReset = Array.FindIndex(
            _dataset.States.ToArray(),
            state => string.Equals(state.Id, fixtureBeforeReset.Id, StringComparison.Ordinal));
        lock (_sync)
        {
            if (fixtureIndexBeforeReset >= 0)
            {
                _fixtureIndex = fixtureIndexBeforeReset;
            }
        }

        CurrentFixture = fixtureBeforeReset;

        if (_roundController.CurrentState != RoundPhase.Reset)
        {
            _roundController.TransitionTo(RoundPhase.Reset, resetConfirmed: true);
        }

        _roundController.TransitionTo(RoundPhase.Idle);
        SelectedCallId = null;
        ResultMessage = null;
        RefreshCommands();
    }

    public async Task StopAsync()
    {
        Task? inactivityTask;
        lock (_sync)
        {
            _isShutdown = true;
            _inactivityCancellation?.Cancel();
            inactivityTask = _inactivityTask;
        }

        await CancelCurrentRoundAsync();
        if (inactivityTask is not null)
        {
            try
            {
                await inactivityTask;
            }
            catch (OperationCanceledException)
            {
            }
        }

        _roundController.StateChanged -= OnRoundStateChanged;
        RefreshCommands();
    }

    private static readonly KeyModifiers StaffChordModifiers =
        KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift;

    private Task StartRoundAsync()
    {
        lock (_sync)
        {
            if (!CanStartRound)
            {
                return Task.CompletedTask;
            }

            SelectedCallId = null;
            ResultMessage = null;
            StorageErrorMessage = null;
            _roundStatisticsRecorded = false;
            var cancellation = new CancellationTokenSource();
            _roundCancellation = cancellation;
            _roundTask = RunRoundLifecycleAsync(cancellation);
            RefreshCommands();
            return _roundTask;
        }
    }

    private async Task RunRoundLifecycleAsync(CancellationTokenSource cancellation)
    {
        await Task.Yield();
        var completed = false;
        try
        {
            await _roundController.RunRoundAsync(cancellation.Token);
            completed = true;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            if (completed)
            {
                RecordCompletedRound();
            }

            FixtureState? nextFixture = null;
            lock (_sync)
            {
                if (ReferenceEquals(_roundCancellation, cancellation))
                {
                    if (completed)
                    {
                        _fixtureIndex = (_fixtureIndex + 1) % _dataset.States.Count;
                        nextFixture = _dataset.States[_fixtureIndex];
                    }

                    _roundCancellation = null;
                    _roundTask = null;
                    cancellation.Dispose();
                }
            }

            if (nextFixture is not null)
            {
                CurrentFixture = nextFixture;
            }

            RefreshCommands();
        }
    }

    private void SelectCall(string? callId)
    {
        if (!CanSelectCall
            || callId is null
            || !CurrentFixture.CallOptions.Contains(callId, StringComparer.Ordinal)
            || _dataset.OutcomeParameters is null)
        {
            return;
        }

        var score = OutcomeEngine.Score(CurrentFixture.ToRoundState(), callId, _dataset.OutcomeParameters);
        var difference = score - CurrentFixture.Baseline.Value;
        ResultMessage = difference > 1e-9
            ? "BEAT BASELINE"
            : Math.Abs(difference) <= 1e-9 ? "MATCHED BASELINE" : "BELOW BASELINE";
        SelectedCallId = callId;
        if (!_roundController.LockDecisionEarly())
        {
            SelectedCallId = null;
            ResultMessage = null;
        }
    }

    private async Task MonitorInactivityAsync(CancellationTokenSource cancellation)
    {
        try
        {
            await _timer.DelayAsync(TimeSpan.FromSeconds(_options.SessionIdleSec), cancellation.Token);
            var isCurrent = false;
            lock (_sync)
            {
                isCurrent = ReferenceEquals(_inactivityCancellation, cancellation);
                if (isCurrent)
                {
                    _inactivityCancellation = null;
                    _inactivityTask = null;
                }
            }

            if (isCurrent)
            {
                await ReturnToIdleAsync();
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            lock (_sync)
            {
                if (ReferenceEquals(_inactivityCancellation, cancellation))
                {
                    _inactivityCancellation = null;
                    _inactivityTask = null;
                }

                cancellation.Dispose();
            }
        }
    }

    private async Task ReturnToIdleAsync()
    {
        await CancelCurrentRoundAsync();
        IsResetConfirmationPending = false;
        SelectedCallId = null;
        ResultMessage = null;
        RefreshCommands();
    }

    private async Task CancelCurrentRoundAsync()
    {
        Task? roundTask;
        lock (_sync)
        {
            _roundCancellation?.Cancel();
            roundTask = _roundTask;
        }

        if (roundTask is not null)
        {
            await roundTask;
        }
    }

    private void OnRoundStateChanged(object? sender, RoundPhase phase)
    {
        if (phase == RoundPhase.Reveal)
        {
            if (SelectedCallId is null)
            {
                ResultMessage = NoCallSelectedMessage;
            }

        }

        CurrentPhase = phase;
    }

    private void PopulateCallOptions()
    {
        CallOptions.Clear();
        foreach (var callId in _currentFixture.CallOptions)
        {
            CallOptions.Add(new CallOptionItem(
                callId,
                SelectCallCommand,
                18 * TextScale,
                string.Format(System.Globalization.CultureInfo.InvariantCulture, _strings.CallOptionScreenReaderFormat, callId)));
        }
    }

    private void RecordCompletedRound()
    {
        if (_roundStatisticsRecorded)
        {
            return;
        }

        _roundStatisticsRecorded = true;
        if (_leaderboardStore is null || _dataset.OutcomeParameters is null)
        {
            return;
        }

        var playerWon = SelectedCallId is not null
            && OutcomeEngine.Score(CurrentFixture.ToRoundState(), SelectedCallId, _dataset.OutcomeParameters)
            > CurrentFixture.Baseline.Value + 1e-9;
        var crowdWon = HasWinningCrowdPlurality();

        try
        {
            _leaderboardStore.RecordCompletedRound(playerWon, crowdWon);
            StorageErrorMessage = null;
        }
        catch (AtomicWriteException)
        {
            StorageErrorMessage = _strings.StorageWriteFailed;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            StorageErrorMessage = _strings.LeaderboardUnavailable;
        }
    }

    private bool HasWinningCrowdPlurality()
    {
        if (_crowdCoordinator is null || _dataset.OutcomeParameters is null)
        {
            return false;
        }

        var tallies = _crowdCoordinator.CurrentTally;
        if (tallies.Count == 0)
        {
            return false;
        }

        var maximumVotes = tallies.Max(tally => tally.Count);
        if (maximumVotes == 0)
        {
            return false;
        }

        var leaders = tallies.Where(tally => tally.Count == maximumVotes).ToArray();
        if (leaders.Length != 1)
        {
            return false;
        }

        var score = OutcomeEngine.Score(CurrentFixture.ToRoundState(), leaders[0].CallId, _dataset.OutcomeParameters);
        return score > CurrentFixture.Baseline.Value + 1e-9;
    }

    private void IncreaseTextSize()
    {
        TextScale = Math.Min(2, Math.Round(TextScale + 0.1, 1));
    }

    private void ToggleHighContrast()
    {
        IsHighContrast = !IsHighContrast;
    }

    private void DecreaseTextSize()
    {
        TextScale = Math.Max(1, Math.Round(TextScale - 0.1, 1));
    }

    private void RefreshCommands()
    {
        OnPropertyChanged(nameof(CanStartRound));
        OnPropertyChanged(nameof(CanSelectCall));
        OnPropertyChanged(nameof(IsModelUnavailable));
        StartRoundCommand?.NotifyCanExecuteChanged();
        SelectCallCommand?.NotifyCanExecuteChanged();
    }
}