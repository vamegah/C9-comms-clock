using C9CommsClock.Core;

namespace C9CommsClock.Data;

public sealed record FixtureBaseline(double Value, string MedianCall);

public sealed record FixtureState(
    string Id,
    int Minute,
    int GoldDiff,
    int ObjectiveScoreUs,
    int ObjectiveScoreThem,
    string MapZone,
    int AliveUs,
    int AliveThem,
    IReadOnlyList<string> CallOptions,
    FixtureBaseline Baseline,
    IReadOnlyDictionary<string, double> Scores,
    bool Synthetic)
{
    public RoundState ToRoundState()
    {
        return new RoundState(Minute, GoldDiff, ObjectiveScoreUs, ObjectiveScoreThem, AliveUs, AliveThem);
    }
}