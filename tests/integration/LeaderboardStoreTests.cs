using System.Diagnostics;
using System.Text.Json;
using C9CommsClock.Data;
using Microsoft.Extensions.Logging;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class LeaderboardStoreTests
{
    [Fact]
    public void ReadCreatesApprovedOfflineSchema()
    {
        using var directory = new TemporaryDirectory();
        var store = new LeaderboardStore(directory.Path);

        var snapshot = store.Read();

        Assert.Equal("1.0.0", snapshot.SchemaVersion);
        Assert.True(snapshot.Offline);
        Assert.Equal(0, snapshot.Sessions);
        Assert.Equal(0, snapshot.PlayerWins);
        Assert.Equal(0, snapshot.CrowdWins);
        Assert.True(DateTimeOffset.TryParse(snapshot.UpdatedAt, out var updatedAt));
        Assert.Equal(TimeSpan.Zero, updatedAt.Offset);

        using var document = JsonDocument.Parse(File.ReadAllText(store.FilePath));
        Assert.Equal("1.0.0", document.RootElement.GetProperty("schema_version").GetString());
        Assert.True(document.RootElement.GetProperty("offline").GetBoolean());
    }

    [Fact]
    public void CompletedRoundsIncrementOnlyApprovedAggregateCounters()
    {
        using var directory = new TemporaryDirectory();
        var store = new LeaderboardStore(directory.Path);
        store.RecordCompletedRound(playerWon: true, crowdWon: false);
        store.RecordCompletedRound(playerWon: false, crowdWon: true);
        store.RecordCompletedRound(playerWon: false, crowdWon: false);

        var snapshot = store.Read();

        Assert.Equal(3, snapshot.Sessions);
        Assert.Equal(1, snapshot.PlayerWins);
        Assert.Equal(1, snapshot.CrowdWins);
    }

    [Fact]
    public void ConcurrentStoresDoNotLoseCompletedRounds()
    {
        using var directory = new TemporaryDirectory();
        var stores = Enumerable.Range(0, 4)
            .Select(_ => new LeaderboardStore(directory.Path))
            .ToArray();

        Parallel.For(0, 40, index => stores[index % stores.Length].RecordCompletedRound(false, false));

        Assert.Equal(40, new LeaderboardStore(directory.Path).Read().Sessions);
    }

    [Fact]
    public async Task ConcurrentProcessesDoNotLoseCompletedRounds()
    {
        using var directory = new TemporaryDirectory();
        var peerAssembly = FindPeerAssembly();
        var processes = Enumerable.Range(0, 2)
            .Select(_ => CreateWriterProcess(peerAssembly, directory.Path, writeCount: 20))
            .ToArray();
        var started = new bool[processes.Length];

        try
        {
            for (var index = 0; index < processes.Length; index++)
            {
                started[index] = processes[index].Start();
                Assert.True(started[index]);
            }
            var standardOutputTasks = processes.Select(process => process.StandardOutput.ReadToEndAsync()).ToArray();
            var standardErrorTasks = processes.Select(process => process.StandardError.ReadToEndAsync()).ToArray();
            await Task.WhenAll(processes.Select(process => process.WaitForExitAsync()))
                .WaitAsync(TimeSpan.FromSeconds(30));
            var standardOutputs = await Task.WhenAll(standardOutputTasks);
            var standardErrors = await Task.WhenAll(standardErrorTasks);

            for (var index = 0; index < processes.Length; index++)
            {
                Assert.True(
                    processes[index].ExitCode == 0,
                    $"Writer process failed. stdout: {standardOutputs[index]} stderr: {standardErrors[index]}");
                Assert.Empty(standardErrors[index]);
            }
        }
        finally
        {
            foreach (var process in processes)
            {
                if (started[Array.IndexOf(processes, process)] && !process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit();
                }

                process.Dispose();
            }
        }

        Assert.Equal(40, new LeaderboardStore(directory.Path).Read().Sessions);
    }

    [Fact]
    public void LockContentionTimesOutAtApprovedBoundWithoutChangingLeaderboard()
    {
        using var directory = new TemporaryDirectory();
        var logger = new CapturingLogger<LeaderboardStore>();
        var store = new LeaderboardStore(directory.Path, logger);
        _ = store.Read();
        var original = File.ReadAllText(store.FilePath);
        var lockPath = Path.Combine(directory.Path, ".leaderboard.lock");
        using var heldLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var timer = Stopwatch.StartNew();

        Assert.Throws<IOException>(() => store.RecordCompletedRound(playerWon: true, crowdWon: false));

        Assert.InRange(timer.Elapsed, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(8));
        Assert.Equal(original, File.ReadAllText(store.FilePath));
        Assert.Contains(logger.Messages, message => message.Contains("C9-IO-001", StringComparison.Ordinal));
    }

    [Fact]
    public void ResetClearsAllAggregateCounters()
    {
        using var directory = new TemporaryDirectory();
        var store = new LeaderboardStore(directory.Path);
        store.RecordCompletedRound(playerWon: true, crowdWon: true);

        store.Reset();

        var snapshot = store.Read();
        Assert.Equal(0, snapshot.Sessions);
        Assert.Equal(0, snapshot.PlayerWins);
        Assert.Equal(0, snapshot.CrowdWins);
    }

    [Fact]
    public void CorruptLeaderboardIsNotSilentlyReplaced()
    {
        using var directory = new TemporaryDirectory();
        var store = new LeaderboardStore(directory.Path);
        Directory.CreateDirectory(directory.Path);
        File.WriteAllText(store.FilePath, "{invalid json");

        Assert.Throws<InvalidDataException>(() => store.Read());

        Assert.Equal("{invalid json", File.ReadAllText(store.FilePath));
    }

    [Fact]
    public void MissingRequiredCounterIsRejectedWithoutInventingZero()
    {
        using var directory = new TemporaryDirectory();
        var store = new LeaderboardStore(directory.Path);
        var incomplete = "{\"schema_version\":\"1.0.0\",\"offline\":true,\"sessions\":4," +
                         "\"player_wins\":2,\"updated_at\":\"2026-01-01T00:00:00+00:00\"}";
        File.WriteAllText(store.FilePath, incomplete);

        Assert.Throws<InvalidDataException>(() => store.Read());

        Assert.Equal(incomplete, File.ReadAllText(store.FilePath));
    }

    [Fact]
    public void AtomicReplacementFailureLogsCodeAndPreservesPreviousLeaderboard()
    {
        using var directory = new TemporaryDirectory();
        var logger = new CapturingLogger<LeaderboardStore>();
        var store = new LeaderboardStore(directory.Path, logger);
        _ = store.Read();
        var original = File.ReadAllText(store.FilePath);

        using (var readLease = new FileStream(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var exception = Assert.Throws<AtomicWriteException>(
                () => store.RecordCompletedRound(playerWon: true, crowdWon: false));
            Assert.Equal(unchecked((int)0x80070005), exception.HResult);
            Assert.Equal(original, File.ReadAllText(store.FilePath));
            Assert.NotEqual(0, readLease.Length);
        }

        Assert.Contains(logger.Messages, message => message.Contains(AtomicWriteException.ErrorCode, StringComparison.Ordinal));
        Assert.DoesNotContain(directory.Path, string.Join(" ", logger.Messages), StringComparison.Ordinal);
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                Messages.Add(formatter(state, exception));
            }
        }
    }

    private static Process CreateWriterProcess(string peerAssembly, string dataDirectory, int writeCount)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add("exec");
        startInfo.ArgumentList.Add(peerAssembly);
        startInfo.ArgumentList.Add("--leaderboard-write");
        startInfo.ArgumentList.Add(dataDirectory);
        startInfo.ArgumentList.Add(writeCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new Process { StartInfo = startInfo };
    }

    private static string FindPeerAssembly()
    {
        var outputDirectory = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = outputDirectory.Parent?.Name
            ?? throw new InvalidOperationException("The test output configuration could not be determined.");
        var peerAssembly = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..",
            "..",
            "..",
            "IpcPeer",
            "bin",
            configuration,
            "net8.0",
            "C9-CommsClock.IpcPeer.dll"));
        return File.Exists(peerAssembly)
            ? peerAssembly
            : throw new FileNotFoundException("The IPC test peer assembly was not built.", peerAssembly);
    }
}