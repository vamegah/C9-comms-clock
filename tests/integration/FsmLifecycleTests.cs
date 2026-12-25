using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using C9CommsClock.Core;
using C9CommsClock.Data;
using C9CommsClock.Service;
using Microsoft.Extensions.Logging;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class FsmLifecycleTests
{
    private static readonly (RoundPhase From, RoundPhase To)[] LegalTransitions =
    [
        (RoundPhase.Idle, RoundPhase.ShowState),
        (RoundPhase.ShowState, RoundPhase.Decision),
        (RoundPhase.Decision, RoundPhase.Reveal),
        (RoundPhase.Reveal, RoundPhase.Idle),
        (RoundPhase.Idle, RoundPhase.Reset),
        (RoundPhase.ShowState, RoundPhase.Reset),
        (RoundPhase.Decision, RoundPhase.Reset),
        (RoundPhase.Reveal, RoundPhase.Reset),
        (RoundPhase.Reset, RoundPhase.Idle)
    ];

    [Fact]
    public void EveryLegalTransitionIsAcceptedAndEveryOtherEdgeIsRejected()
    {
        foreach (var transition in LegalTransitions)
        {
            var confirmed = transition.To == RoundPhase.Reset;
            Assert.Equal(
                transition.To,
                RoundStateMachine.Transition(transition.From, transition.To, confirmed));
        }

        foreach (var from in Enum.GetValues<RoundPhase>())
        {
            foreach (var to in Enum.GetValues<RoundPhase>())
            {
                var isLegal = LegalTransitions.Contains((from, to));
                var confirmed = false;
                if (!isLegal || to == RoundPhase.Reset)
                {
                    Assert.Throws<InvalidTransitionError>(() => RoundStateMachine.Transition(from, to, confirmed));
                }
            }
        }
    }

    [Fact]
    public void IllegalControllerTransitionLogsAndRecoversToIdle()
    {
        var logger = new RecordingLogger<RoundController>();
        var controller = new RoundController(logger, new ControlledRoundTimer());

        var exception = Assert.Throws<InvalidTransitionError>(
            () => RoundStateMachine.Transition(RoundPhase.Idle, RoundPhase.Decision));

        Assert.Equal(InvalidTransitionError.ErrorCode, exception.Code);
        Assert.Equal(RoundPhase.Idle.ToString(), exception.CurrentState);
        Assert.Equal(RoundPhase.Decision.ToString(), exception.RequestedState);

        Assert.Equal(RoundPhase.Idle, controller.TransitionTo(RoundPhase.Decision));
        Assert.Equal(RoundPhase.Idle, controller.CurrentState);
        Assert.Contains(logger.Messages, message => message.Contains("C9-STATE-001", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EarlyLockCancelsDecisionTimerAndCompletesTheRound()
    {
        var timer = new ControlledRoundTimer();
        var controller = new RoundController(new RecordingLogger<RoundController>(), timer);
        using var shutdown = new CancellationTokenSource();

        var round = controller.RunRoundAsync(shutdown.Token);
        var showState = await timer.NextRequestAsync(shutdown.Token);
        Assert.Equal(TimeSpan.FromSeconds(5), showState.Duration);
        showState.Complete();

        var decision = await timer.NextRequestAsync(shutdown.Token);
        Assert.Equal(TimeSpan.FromSeconds(45), decision.Duration);
        Assert.True(controller.LockDecisionEarly());
        Assert.True(decision.CancellationToken.IsCancellationRequested);

        var reveal = await timer.NextRequestAsync(shutdown.Token);
        Assert.Equal(TimeSpan.FromSeconds(8), reveal.Duration);
        reveal.Complete();

        await round;
        Assert.Equal(RoundPhase.Idle, controller.CurrentState);
    }

    [Fact]
    public async Task FullRoundUsesTheConfiguredDurationsAndReturnsToIdle()
    {
        var timer = new ControlledRoundTimer();
        var controller = new RoundController(new RecordingLogger<RoundController>(), timer);
        using var shutdown = new CancellationTokenSource();

        var round = controller.RunRoundAsync(shutdown.Token);
        foreach (var expectedDuration in new[]
                 {
                     RoundController.ShowStateDuration,
                     RoundController.DecisionDuration,
                     RoundController.RevealDuration
                 })
        {
            var request = await timer.NextRequestAsync(shutdown.Token);
            Assert.Equal(expectedDuration, request.Duration);
            request.Complete();
        }

        await round;

        Assert.Equal(RoundPhase.Idle, controller.CurrentState);
        Assert.True(
            RoundController.ShowStateDuration + RoundController.DecisionDuration + RoundController.RevealDuration
            < TimeSpan.FromSeconds(60));
    }

    [Fact]
    public void AverageStateTransitionStaysBelowSixteenMilliseconds()
    {
        const int measurements = 1_000;
        _ = RoundStateMachine.Transition(RoundPhase.Idle, RoundPhase.ShowState);

        var stopwatch = Stopwatch.StartNew();
        for (var measurement = 0; measurement < measurements; measurement++)
        {
            _ = RoundStateMachine.Transition(RoundPhase.Idle, RoundPhase.ShowState);
        }

        stopwatch.Stop();
        Assert.True(stopwatch.Elapsed / measurements < TimeSpan.FromMilliseconds(16));
    }

    [Fact]
    public async Task ShutdownCancelsPendingTimerAndReturnsControllerToIdle()
    {
        var timer = new ControlledRoundTimer();
        var controller = new RoundController(new RecordingLogger<RoundController>(), timer);
        using var shutdown = new CancellationTokenSource();

        var round = controller.RunRoundAsync(shutdown.Token);
        var showState = await timer.NextRequestAsync(shutdown.Token);
        shutdown.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => round);
        Assert.True(showState.CancellationToken.IsCancellationRequested);
        Assert.Equal(RoundPhase.Idle, controller.CurrentState);
    }

    [Fact]
    public void AllTaskDelayCallsPassACancellationToken()
    {
        var sourceDirectory = Path.Combine(FindProjectRoot(), "src");
        var delayCalls = Directory.EnumerateFiles(sourceDirectory, "*.cs", SearchOption.AllDirectories)
            .SelectMany(path => Regex.Matches(
                    File.ReadAllText(path),
                    @"Task\.Delay\s*\((?<arguments>[^;]+?)\)\s*;",
                    RegexOptions.CultureInvariant)
                .Select(match => (Path: path, Arguments: match.Groups["arguments"].Value)))
            .ToArray();

        Assert.NotEmpty(delayCalls);
        Assert.All(delayCalls, call => Assert.True(
            call.Arguments.Contains("cancellationToken", StringComparison.OrdinalIgnoreCase),
            $"Task.Delay call in {call.Path} does not pass a cancellation token."));
    }

    [Fact]
    public void StaleOwnerRotatesPreviousSessionAndLogsRecovery()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var logger = new RecordingLogger<SessionRecovery>();
            var lockPath = Path.Combine(directory, "session.lock");
            var sessionPath = Path.Combine(directory, "session.json");
            File.WriteAllText(lockPath, JsonSerializer.Serialize(new
            {
                process_id = int.MaxValue,
                process_started_at_utc = DateTimeOffset.UtcNow.AddDays(-1)
            }));
            File.WriteAllText(sessionPath, "{\"state\":\"Decision\"}");

            using (new SessionRecovery(logger).Acquire(directory))
            {
                var archivedSession = Assert.Single(Directory.EnumerateFiles(directory, "session.recovered.*.json"));
                Assert.Equal("{\"state\":\"Decision\"}", File.ReadAllText(archivedSession));
                Assert.Equal("{\"state\":\"Idle\"}", File.ReadAllText(sessionPath));
                Assert.Contains(logger.Messages, message =>
                    message.Contains("RECOVERED", StringComparison.Ordinal)
                    && message.Contains("C9-STATE-002", StringComparison.Ordinal));
                Assert.True(File.Exists(lockPath));
            }

            Assert.False(File.Exists(lockPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LiveOwnerIsNotRecoveredOrRotated()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            using var process = Process.GetCurrentProcess();
            var sessionPath = Path.Combine(directory, "session.json");
            File.WriteAllText(Path.Combine(directory, "session.lock"), JsonSerializer.Serialize(new
            {
                process_id = process.Id,
                process_started_at_utc = new DateTimeOffset(process.StartTime.ToUniversalTime())
            }));
            File.WriteAllText(sessionPath, "{\"state\":\"Decision\"}");

            using (new SessionRecovery(new RecordingLogger<SessionRecovery>()).Acquire(directory))
            {
                Assert.Equal("{\"state\":\"Decision\"}", File.ReadAllText(sessionPath));
                Assert.Empty(Directory.EnumerateFiles(directory, "session.recovered.*.json"));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void InvalidLockRecordFailsClosedWithoutRotatingSession()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var lockPath = Path.Combine(directory, "session.lock");
            var sessionPath = Path.Combine(directory, "session.json");
            File.WriteAllText(lockPath, "not-json");
            File.WriteAllText(sessionPath, "{\"state\":\"Decision\"}");

            Assert.Throws<InvalidDataException>(
                () => new SessionRecovery(new RecordingLogger<SessionRecovery>()).Acquire(directory));

            Assert.Equal("not-json", File.ReadAllText(lockPath));
            Assert.Equal("{\"state\":\"Decision\"}", File.ReadAllText(sessionPath));
            Assert.Empty(Directory.EnumerateFiles(directory, "session.recovered.*.json"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void MissingLockStartsIdleAndRemovesOwnedLockOnDispose()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var lockPath = Path.Combine(directory, "session.lock");
            var sessionPath = Path.Combine(directory, "session.json");
            using (new SessionRecovery(new RecordingLogger<SessionRecovery>()).Acquire(directory))
            {
                Assert.True(File.Exists(lockPath));
                Assert.Equal("{\"state\":\"Idle\"}", File.ReadAllText(sessionPath));
            }

            Assert.False(File.Exists(lockPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ApplicationStartupRecoversStaleSessionLock()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "session.lock"), JsonSerializer.Serialize(new
            {
                process_id = int.MaxValue,
                process_started_at_utc = DateTimeOffset.UtcNow.AddDays(-1)
            }));
            File.WriteAllText(Path.Combine(directory, "session.json"), "{\"state\":\"Decision\"}");
            using var application = AppProcess.Create();

            var result = await application.RunAsync(
                ["--smoke"],
                new Dictionary<string, string> { ["C9_DATA_DIR"] = directory });

            AppProcess.AssertExitCode(result, 0, nameof(ApplicationStartupRecoversStaleSessionLock));
            Assert.Contains("RECOVERED", result.StandardOutput, StringComparison.Ordinal);
            Assert.Contains("C9-STATE-002", result.StandardOutput, StringComparison.Ordinal);
            Assert.Equal("{\"state\":\"Idle\"}", File.ReadAllText(Path.Combine(directory, "session.json")));
            Assert.Single(Directory.EnumerateFiles(directory, "session.recovered.*.json"));
            Assert.False(File.Exists(Path.Combine(directory, "session.lock")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string FindProjectRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "C9-CommsClock.csproj")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("The project root could not be located from the test output directory.");
    }

    private static string CreateTemporaryDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"C9-CommsClock-F2-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private sealed class ControlledRoundTimer : IRoundTimer
    {
        private readonly Channel<DelayRequest> _requests = Channel.CreateUnbounded<DelayRequest>();

        public async Task DelayAsync(TimeSpan duration, CancellationToken cancellationToken)
        {
            var request = new DelayRequest(duration, cancellationToken);
            await _requests.Writer.WriteAsync(request, CancellationToken.None);
            await request.Completion.Task.WaitAsync(cancellationToken);
        }

        public ValueTask<DelayRequest> NextRequestAsync(CancellationToken cancellationToken)
        {
            return _requests.Reader.ReadAsync(cancellationToken);
        }
    }

    private sealed class DelayRequest(TimeSpan duration, CancellationToken cancellationToken)
    {
        public TimeSpan Duration { get; } = duration;

        public CancellationToken CancellationToken { get; } = cancellationToken;

        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Complete()
        {
            Completion.TrySetResult();
        }
    }

    private sealed class RecordingLogger<T> : ILogger<T>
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
            Messages.Add(formatter(state, exception));
        }
    }
}