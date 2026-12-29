using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class LeaderboardStartupTests
{
    [Fact]
    public async Task CorruptLeaderboardExitsWithGenericIoCodeWithoutStackTrace()
    {
        using var app = AppProcess.Create();
        var dataDirectory = Path.Combine(app.OutputDirectory, "data");
        Directory.CreateDirectory(dataDirectory);
        File.WriteAllText(Path.Combine(dataDirectory, "leaderboard.json"), "{invalid json");

        var result = await app.RunAsync(
            ["--crowd"],
            new Dictionary<string, string> { ["C9_DATA_DIR"] = dataDirectory });

        AppProcess.AssertExitCode(result, 3, "corrupt leaderboard in crowd startup");
        Assert.Contains("C9-IO-001", result.StandardError);
        Assert.DoesNotContain("   at ", result.StandardError, StringComparison.Ordinal);
        Assert.Equal("{invalid json", File.ReadAllText(Path.Combine(dataDirectory, "leaderboard.json")));
    }
}