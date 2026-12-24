using C9CommsClock.Core;
using Microsoft.Extensions.Logging;

namespace C9CommsClock.Service;

public sealed class RoundController
{
    public static readonly TimeSpan ShowStateDuration = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan DecisionDuration = TimeSpan.FromSeconds(45);
    public static readonly TimeSpan RevealDuration = TimeSpan.FromSeconds(8);

    private readonly object _stateSync = new();
    private readonly SemaphoreSlim _roundLock = new(1, 1);
    private readonly ILogger<RoundController> _logger;
    private readonly IRoundTimer _timer;
    private RoundPhase _currentState = RoundPhase.Idle;
    private TaskCompletionSource<bool>? _decisionLocked;
    private CancellationTokenSource? _decisionTimerCancellation;

    public RoundController(ILogger<RoundController> logger, IRoundTimer timer)
    {
        _logger = logger;
        _timer = timer;
    }

    public event EventHandler<RoundPhase>? StateChanged;

    public RoundPhase CurrentState
    {
        get
        {
            lock (_stateSync)
            {
                return _currentState;
            }
        }
    }

    public RoundPhase TransitionTo(RoundPhase requested, bool resetConfirmed = false)
    {
        RoundPhase result;
        lock (_stateSync)
        {
            try
            {
                _currentState = RoundStateMachine.Transition(_currentState, requested, resetConfirmed);
            }
            catch (InvalidTransitionError exception)
            {
                _logger.LogError(
                    exception,
                    "{event} {Code} {state}",
                    InvalidTransitionError.ErrorCode,
                    InvalidTransitionError.ErrorCode,
                    _currentState.ToString());
                _currentState = RoundPhase.Idle;
            }

            result = _currentState;
        }

        StateChanged?.Invoke(this, result);
        return result;
    }

    public bool LockDecisionEarly()
    {
        TaskCompletionSource<bool>? decisionLocked;
        CancellationTokenSource? decisionTimerCancellation;
        lock (_stateSync)
        {
            if (_currentState != RoundPhase.Decision || _decisionLocked is null)
            {
                return false;
            }

            decisionLocked = _decisionLocked;
            decisionTimerCancellation = _decisionTimerCancellation;
            if (!decisionLocked.TrySetResult(true))
            {
                return false;
            }
        }

        decisionTimerCancellation?.Cancel();
        return true;
    }

    public async Task RunRoundAsync(CancellationToken cancellationToken)
    {
        await _roundLock.WaitAsync(cancellationToken);
        try
        {
            lock (_stateSync)
            {
                _decisionLocked = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            if (TransitionTo(RoundPhase.ShowState) != RoundPhase.ShowState)
            {
                return;
            }

            await _timer.DelayAsync(ShowStateDuration, cancellationToken);

            using var decisionTimerCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            lock (_stateSync)
            {
                _decisionTimerCancellation = decisionTimerCancellation;
            }

            if (TransitionTo(RoundPhase.Decision) != RoundPhase.Decision)
            {
                return;
            }

            var decisionDelay = _timer.DelayAsync(DecisionDuration, decisionTimerCancellation.Token);
            TaskCompletionSource<bool> decisionLocked;
            lock (_stateSync)
            {
                decisionLocked = _decisionLocked!;
            }

            await Task.WhenAny(decisionDelay, decisionLocked.Task);
            if (decisionLocked.Task.IsCompletedSuccessfully)
            {
                decisionTimerCancellation.Cancel();
                try
                {
                    await decisionDelay;
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                }
            }
            else
            {
                await decisionDelay;
            }

            lock (_stateSync)
            {
                _decisionTimerCancellation = null;
            }

            if (TransitionTo(RoundPhase.Reveal) != RoundPhase.Reveal)
            {
                return;
            }

            await _timer.DelayAsync(RevealDuration, cancellationToken);
            TransitionTo(RoundPhase.Idle);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            lock (_stateSync)
            {
                _currentState = RoundPhase.Idle;
            }

            StateChanged?.Invoke(this, RoundPhase.Idle);
            throw;
        }
        finally
        {
            lock (_stateSync)
            {
                _decisionTimerCancellation = null;
                _decisionLocked = null;
            }

            _roundLock.Release();
        }
    }
}