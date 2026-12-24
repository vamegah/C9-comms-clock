namespace C9CommsClock.Core;

public enum RoundPhase
{
    Idle,
    ShowState,
    Decision,
    Reveal,
    Reset
}

public static class RoundStateMachine
{
    private static readonly IReadOnlyDictionary<(RoundPhase From, RoundPhase To), Func<bool, bool>> Transitions =
        new Dictionary<(RoundPhase From, RoundPhase To), Func<bool, bool>>
        {
            [(RoundPhase.Idle, RoundPhase.ShowState)] = _ => true,
            [(RoundPhase.ShowState, RoundPhase.Decision)] = _ => true,
            [(RoundPhase.Decision, RoundPhase.Reveal)] = _ => true,
            [(RoundPhase.Reveal, RoundPhase.Idle)] = _ => true,
            [(RoundPhase.Idle, RoundPhase.Reset)] = IsConfirmed,
            [(RoundPhase.ShowState, RoundPhase.Reset)] = IsConfirmed,
            [(RoundPhase.Decision, RoundPhase.Reset)] = IsConfirmed,
            [(RoundPhase.Reveal, RoundPhase.Reset)] = IsConfirmed,
            [(RoundPhase.Reset, RoundPhase.Idle)] = _ => true
        };

    public static RoundPhase Transition(RoundPhase current, RoundPhase requested, bool resetConfirmed = false)
    {
        if (!Transitions.TryGetValue((current, requested), out var guard) || !guard(resetConfirmed))
        {
            throw new InvalidTransitionError(current.ToString(), requested.ToString());
        }

        return requested;
    }

    private static bool IsConfirmed(bool resetConfirmed)
    {
        return resetConfirmed;
    }
}