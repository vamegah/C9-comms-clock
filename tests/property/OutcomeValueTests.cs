using C9CommsClock.Core;
using Xunit;

namespace C9CommsClock.Tests.Property;

public sealed class OutcomeValueTests
{
    [Fact]
    public void CoreOutcomeValuesCopyEveryField()
    {
        var call = new CallParameters(1, 2, 3) with
        {
            GoldSwing = 4,
            ObjectiveSwing = 5,
            Risk = 6
        };
        Assert.Equal(new CallParameters(4, 5, 6), call);

        var clamp = new OutcomeClampParameters(1, 2, 3, 4, 5) with
        {
            GoldDenominator = 6,
            ObjectiveDenominator = 7,
            AliveDenominator = 8,
            MinuteBase = 9,
            MinuteSpan = 10
        };
        Assert.Equal(new OutcomeClampParameters(6, 7, 8, 9, 10), clamp);

        var weights = new OutcomeWeights(1, 2, 3) with
        {
            Gold = 4,
            Objective = 5,
            Risk = 6
        };
        Assert.Equal(new OutcomeWeights(4, 5, 6), weights);

        var state = new RoundState(1, 2, 3, 4, 5, 6) with
        {
            Minute = 7,
            GoldDiff = 8,
            ObjectiveScoreUs = 9,
            ObjectiveScoreThem = 10,
            AliveUs = 11,
            AliveThem = 12
        };
        Assert.Equal(new RoundState(7, 8, 9, 10, 11, 12), state);

        var parameters = OutcomeTestData.LoadModel() with
        {
            Calls = new Dictionary<string, CallParameters>(StringComparer.Ordinal),
            Clamp = new OutcomeClampParameters(6, 7, 8, 9, 10),
            Weights = new OutcomeWeights(11, 12, 13),
            RiskEscalation = 14,
            GoldEscalationAlive = 15,
            GoldEscalationMinute = 16
        };
        Assert.Empty(parameters.Calls);
        Assert.Equal(new OutcomeClampParameters(6, 7, 8, 9, 10), parameters.Clamp);
        Assert.Equal(new OutcomeWeights(11, 12, 13), parameters.Weights);
        Assert.Equal(14, parameters.RiskEscalation);
        Assert.Equal(15, parameters.GoldEscalationAlive);
        Assert.Equal(16, parameters.GoldEscalationMinute);
    }
}