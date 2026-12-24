namespace C9CommsClock.Core;

public sealed record RoundState(
    int Minute,
    int GoldDiff,
    int ObjectiveScoreUs,
    int ObjectiveScoreThem,
    int AliveUs,
    int AliveThem);