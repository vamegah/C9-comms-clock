using System.Text.Json;
using C9CommsClock.Core;
using Xunit;

namespace C9CommsClock.Tests.Property;

public sealed class FixtureParityTests
{
    private static readonly OutcomeParameters Parameters = OutcomeTestData.LoadModel();

    [Fact]
    public void EveryFixtureScoreAndStoredBaselineMatchesTheEngine()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "states.json")));
        var states = fixture.RootElement.GetProperty("states");

        foreach (var fixtureState in states.EnumerateArray())
        {
            var state = OutcomeTestData.ReadState(fixtureState);
            var scores = fixtureState.GetProperty("scores");
            var computed = fixtureState.GetProperty("call_options").EnumerateArray()
                .Select(callId => callId.GetString()!)
                .Select(callId => (CallId: callId, Score: OutcomeEngine.Score(state, callId, Parameters)))
                .ToArray();

            foreach (var result in computed)
            {
                Assert.InRange(
                    Math.Abs(result.Score - scores.GetProperty(result.CallId).GetDouble()),
                    0,
                    1e-9);
            }

            var orderedScores = computed.Select(result => result.Score).Order().ToArray();
            var baselineValue = (orderedScores[1] + orderedScores[2]) / 2;
            var storedBaseline = fixtureState.GetProperty("baseline");
            Assert.InRange(Math.Abs(baselineValue - storedBaseline.GetProperty("value").GetDouble()), 0, 1e-9);

            var closestDistance = computed.Min(result => Math.Abs(result.Score - baselineValue));
            var medianCall = computed
                .Where(result => Math.Abs(Math.Abs(result.Score - baselineValue) - closestDistance) <= 1e-9)
                .OrderBy(result => RiskEffective(state, Parameters.Calls[result.CallId], Parameters))
                .ThenBy(result => result.CallId, StringComparer.Ordinal)
                .First()
                .CallId;
            Assert.Equal(storedBaseline.GetProperty("median_call").GetString(), medianCall);
        }
    }

    private static double RiskEffective(RoundState state, CallParameters call, OutcomeParameters parameters)
    {
        var alive = Math.Clamp(
            ((double)state.AliveUs - state.AliveThem) / parameters.Clamp.AliveDenominator,
            -1,
            1);
        return call.Risk * (1 + parameters.RiskEscalation * Math.Max(0, -alive));
    }
}