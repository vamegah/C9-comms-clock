namespace C9CommsClock.Core;

public static class OutcomeEngine
{
    public static double Score(RoundState state, string callId, OutcomeParameters parameters)
    {
        if (!parameters.Calls.TryGetValue(callId, out var call))
        {
            throw new ArgumentOutOfRangeException(nameof(callId), callId, "Call ID is not in the approved design model.");
        }

        var limits = parameters.Clamp;
        _ = Math.Clamp((double)state.GoldDiff / limits.GoldDenominator, -1, 1);
        var objective = Math.Clamp(
            ((double)state.ObjectiveScoreUs - state.ObjectiveScoreThem) / limits.ObjectiveDenominator,
            -1,
            1);
        var alive = Math.Clamp(
            ((double)state.AliveUs - state.AliveThem) / limits.AliveDenominator,
            -1,
            1);
        var minute = Math.Clamp((state.Minute - limits.MinuteBase) / limits.MinuteSpan, 0, 1);

        var goldEffective = call.GoldSwing
            * (1 + parameters.GoldEscalationAlive * alive)
            * (1 + parameters.GoldEscalationMinute * minute);
        var objectiveEffective = call.ObjectiveSwing * (1 + parameters.RiskEscalation * objective);
        var riskEffective = call.Risk * (1 + parameters.RiskEscalation * Math.Max(0, -alive));

        return parameters.Weights.Gold * goldEffective
            + parameters.Weights.Objective * objectiveEffective
            - parameters.Weights.Risk * riskEffective;
    }
}