using System.Security.Cryptography;
using C9CommsClock.Core;
using FsCheck;
using FsCheck.Xunit;
using Xunit;

namespace C9CommsClock.Tests.Property;

public sealed class OutcomeEngineProperties
{
    private const string CallId = "CALL_TRADE_SIDE";
    private static readonly OutcomeParameters Parameters = OutcomeTestData.LoadModel();

    [Property(MaxTest = 100)]
    public bool ScoreIsIdempotent(int minute, int goldDiff, int objectiveUs, int objectiveThem, int aliveUs, int aliveThem)
    {
        var state = new RoundState(minute, goldDiff, objectiveUs, objectiveThem, aliveUs, aliveThem);
        var first = OutcomeEngine.Score(state, CallId, Parameters);
        var second = OutcomeEngine.Score(state, CallId, Parameters);
        return BitConverter.DoubleToInt64Bits(first) == BitConverter.DoubleToInt64Bits(second);
    }

    [Property(MaxTest = 100)]
    public bool IncreasingRiskNeverIncreasesScore(
        int risk,
        int increase,
        int minute,
        int goldDiff,
        int objectiveUs,
        int objectiveThem,
        int aliveUs,
        int aliveThem)
    {
        var state = new RoundState(minute, goldDiff, objectiveUs, objectiveThem, aliveUs, aliveThem);
        var originalCall = Parameters.Calls[CallId];
        var lowerRisk = Math.Abs((long)risk) % 10_000 / 1_000.0;
        var higherRisk = lowerRisk + Math.Abs((long)increase) % 10_000 / 1_000.0;
        var lowerModel = OutcomeTestData.WithCall(Parameters, CallId, originalCall with { Risk = lowerRisk });
        var higherModel = OutcomeTestData.WithCall(Parameters, CallId, originalCall with { Risk = higherRisk });

        return OutcomeEngine.Score(state, CallId, higherModel)
            <= OutcomeEngine.Score(state, CallId, lowerModel) + 1e-12;
    }

    [Property(MaxTest = 100)]
    public bool GoldSwingTermIsAntisymmetric(
        int swing,
        int minute,
        int goldDiff,
        int objectiveUs,
        int objectiveThem,
        int aliveUs,
        int aliveThem)
    {
        var state = new RoundState(minute, goldDiff, objectiveUs, objectiveThem, aliveUs, aliveThem);
        var originalCall = Parameters.Calls[CallId];
        var magnitude = Math.Abs((long)swing) % 10_000 / 1_000.0;
        var positive = OutcomeTestData.WithCall(Parameters, CallId, originalCall with { GoldSwing = magnitude });
        var negative = OutcomeTestData.WithCall(Parameters, CallId, originalCall with { GoldSwing = -magnitude });
        var zero = OutcomeTestData.WithCall(Parameters, CallId, originalCall with { GoldSwing = 0 });
        var positiveScore = OutcomeEngine.Score(state, CallId, positive);
        var negativeScore = OutcomeEngine.Score(state, CallId, negative);
        var zeroScore = OutcomeEngine.Score(state, CallId, zero);

        return Math.Abs(positiveScore + negativeScore - 2 * zeroScore) <= 1e-9;
    }

    [Property(MaxTest = 100)]
    public bool ApprovedCallsStayWithinTheSpecifiedOutputBounds(
        int minute,
        int goldDiff,
        int objectiveUs,
        int objectiveThem,
        int aliveUs,
        int aliveThem)
    {
        var state = new RoundState(minute, goldDiff, objectiveUs, objectiveThem, aliveUs, aliveThem);
        return Parameters.Calls.Keys.All(callId =>
        {
            var score = OutcomeEngine.Score(state, callId, Parameters);
            return score >= -2.5 && score <= 3.0;
        });
    }

    [Fact]
    public void OneHundredRepeatedScoresHaveIdenticalHashes()
    {
        var state = new RoundState(24, -1800, 1, 2, 4, 3);
        var expectedHash = ScoreHash(OutcomeEngine.Score(state, CallId, Parameters));

        for (var run = 0; run < 100; run++)
        {
            Assert.Equal(expectedHash, ScoreHash(OutcomeEngine.Score(state, CallId, Parameters)));
        }
    }

    [Fact]
    public void UnknownCallIdIsRejected()
    {
        var state = new RoundState(24, -1800, 1, 2, 4, 3);

        Assert.Throws<ArgumentOutOfRangeException>(() => OutcomeEngine.Score(state, "UNKNOWN_CALL", Parameters));
    }

    private static string ScoreHash(double score)
    {
        return Convert.ToHexString(SHA256.HashData(BitConverter.GetBytes(score)));
    }
}