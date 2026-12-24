namespace C9CommsClock.Core;

public sealed record CallParameters(double GoldSwing, double ObjectiveSwing, double Risk);

public sealed record OutcomeClampParameters(
    double GoldDenominator,
    double ObjectiveDenominator,
    double AliveDenominator,
    double MinuteBase,
    double MinuteSpan);

public sealed record OutcomeWeights(double Gold, double Objective, double Risk);

public sealed record OutcomeParameters(
    IReadOnlyDictionary<string, CallParameters> Calls,
    OutcomeClampParameters Clamp,
    OutcomeWeights Weights,
    double RiskEscalation,
    double GoldEscalationAlive,
    double GoldEscalationMinute);