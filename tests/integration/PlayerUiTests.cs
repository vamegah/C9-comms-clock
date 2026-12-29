using System.Threading.Channels;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using C9CommsClock;
using C9CommsClock.Configuration;
using C9CommsClock.Core;
using C9CommsClock.Data;
using C9CommsClock.Service;
using C9CommsClock.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class PlayerUiTests
{
    [Fact]
    public void ViewModelUsesValidatedFixtureOrderAndLabelsSyntheticMetrics()
    {
        var (viewModel, _, _) = CreateViewModel();

        Assert.Equal(RoundPhase.Idle, viewModel.CurrentPhase);
        Assert.Equal("S-0001", viewModel.CurrentFixture.Id);
        Assert.Equal(4, viewModel.CallOptions.Count);
        Assert.StartsWith("SYNTHETIC | c9-synthetic-2026 | n=120", viewModel.DatasetLabel, StringComparison.Ordinal);
        Assert.True(viewModel.CanStartRound);
        Assert.Equal(viewModel.CurrentFixture.CallOptions, viewModel.CallOptions.Select(option => option.Id));
    }

    [Fact]
    public void MissingDesignModelDisablesRoundStart()
    {
        var (dataset, options, strings, timer) = LoadInputs();
        var degradedDataset = dataset with { ModelConfigured = false, OutcomeParameters = null };
        var controller = new RoundController(NullLogger<RoundController>.Instance, timer);
        var viewModel = new PlayerViewModel(degradedDataset, options, strings, controller, timer);

        Assert.True(viewModel.IsModelUnavailable);
        Assert.Equal("Model unavailable", viewModel.ModelUnavailableMessage);
        Assert.False(viewModel.CanStartRound);
    }

    [Fact]
    public async Task EarlyCallLockRevealsOutcomeAndAdvancesInFixtureOrder()
    {
        using var directory = new TemporaryDirectory();
        var leaderboard = new LeaderboardStore(directory.Path);
        var (viewModel, timer, _) = CreateViewModel(leaderboardStore: leaderboard);
        var round = viewModel.StartRoundCommand.ExecuteAsync(null);
        var showState = await timer.NextAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(RoundPhase.ShowState, viewModel.CurrentPhase);
        showState.Complete();

        var decision = await timer.NextAsync(TimeSpan.FromSeconds(45));
        Assert.Equal(RoundPhase.Decision, viewModel.CurrentPhase);
        var selectedCall = viewModel.CurrentFixture.CallOptions[0];
        viewModel.SelectCallCommand.Execute(selectedCall);

        Assert.True(decision.IsCanceled);
        var reveal = await timer.NextAsync(TimeSpan.FromSeconds(8));
        Assert.Equal(RoundPhase.Reveal, viewModel.CurrentPhase);
        Assert.Equal(selectedCall, viewModel.SelectedCallId);
        Assert.NotNull(viewModel.ResultMessage);
        Assert.Contains(viewModel.ResultMessage!, new[] { "BEAT BASELINE", "MATCHED BASELINE", "BELOW BASELINE" });
        Assert.Equal(0, leaderboard.Read().Sessions);
        Assert.Equal(0, leaderboard.Read().PlayerWins);
        reveal.Complete();
        await round;

        Assert.Equal(RoundPhase.Idle, viewModel.CurrentPhase);
        Assert.Equal("S-0002", viewModel.CurrentFixture.Id);
        Assert.Equal(1, leaderboard.Read().Sessions);
        Assert.Equal(1, leaderboard.Read().PlayerWins);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task DecisionTimeoutShowsNoCallWithoutScoringAndAdvancesAfterReveal()
    {
        using var directory = new TemporaryDirectory();
        var leaderboard = new LeaderboardStore(directory.Path);
        var (viewModel, timer, _) = CreateViewModel(leaderboardStore: leaderboard);
        var round = viewModel.StartRoundCommand.ExecuteAsync(null);
        (await timer.NextAsync(TimeSpan.FromSeconds(5))).Complete();
        var decision = await timer.NextAsync(TimeSpan.FromSeconds(45));
        decision.Complete();
        var reveal = await timer.NextAsync(TimeSpan.FromSeconds(8));

        Assert.Equal(RoundPhase.Reveal, viewModel.CurrentPhase);
        Assert.Null(viewModel.SelectedCallId);
        Assert.Equal("NO CALL SELECTED", viewModel.ResultMessage);
        Assert.Equal(0, leaderboard.Read().Sessions);
        Assert.Equal(0, leaderboard.Read().PlayerWins);
        reveal.Complete();
        await round;

        Assert.Equal("S-0002", viewModel.CurrentFixture.Id);
        Assert.Equal(1, leaderboard.Read().Sessions);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task AtomicWriteFailureShowsStorageBannerAndPreservesPreviousLeaderboard()
    {
        using var directory = new TemporaryDirectory();
        var leaderboard = new LeaderboardStore(directory.Path);
        _ = leaderboard.Read();
        var previousLeaderboard = File.ReadAllText(leaderboard.FilePath);
        using var readLease = new FileStream(
            leaderboard.FilePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read);
        var (viewModel, timer, _) = CreateViewModel(leaderboardStore: leaderboard);
        var round = viewModel.StartRoundCommand.ExecuteAsync(null);
        (await timer.NextAsync(TimeSpan.FromSeconds(5))).Complete();
        _ = await timer.NextAsync(TimeSpan.FromSeconds(45));
        viewModel.SelectCallCommand.Execute(viewModel.CurrentFixture.CallOptions[0]);
        var reveal = await timer.NextAsync(TimeSpan.FromSeconds(8));

        Assert.False(viewModel.HasStorageError);
        Assert.Equal(RoundPhase.Reveal, viewModel.CurrentPhase);
        reveal.Complete();
        await round;

        Assert.True(viewModel.HasStorageError);
        Assert.Contains("C9-STORAGE-001", viewModel.StorageErrorMessage, StringComparison.Ordinal);
        Assert.Equal(previousLeaderboard, File.ReadAllText(leaderboard.FilePath));

        await viewModel.StopAsync();
        readLease.Dispose();
        Assert.Equal(0, leaderboard.Read().Sessions);
    }

    [Fact]
    public async Task CrowdWinRequiresUniquePluralityCallAboveBaseline()
    {
        using var directory = new TemporaryDirectory();
        var (dataset, options, strings, timer) = LoadInputs();
        var leaderboard = new LeaderboardStore(directory.Path);
        var server = new CapturingPlayerIpcServer();
        server.SetConnected(true);
        await using var coordinator = new PlayerCrowdCoordinator(
            server,
            NullLogger<PlayerCrowdCoordinator>.Instance,
            dataset.DatasetId,
            dataset.RowCount,
            dataset.Synthetic);
        var controller = new RoundController(NullLogger<RoundController>.Instance, timer);
        var viewModel = new PlayerViewModel(dataset, options, strings, controller, timer, coordinator, leaderboard);
        await coordinator.StartAsync(CancellationToken.None);

        var firstRound = viewModel.StartRoundCommand.ExecuteAsync(null);
        var firstShow = await timer.NextAsync(TimeSpan.FromSeconds(5));
        var firstSession = await server.NextStateAsync(RoundPhase.ShowState);
        var firstSessionId = Assert.IsType<string>(firstSession.SessionId);
        firstShow.Complete();
        _ = await timer.NextAsync(TimeSpan.FromSeconds(45));
        await server.ReceiveAsync(CreateCrowdVote("CALL_BAIT_AND_COLLAPSE", firstSessionId));
        await server.ReceiveAsync(CreateCrowdVote("CALL_BAIT_AND_COLLAPSE", firstSessionId));
        await server.ReceiveAsync(CreateCrowdVote("CALL_FORCE_OBJECTIVE", firstSessionId));
        viewModel.SelectCallCommand.Execute("CALL_RESET_SCALE");
        var firstRevealState = await server.NextStateAsync(RoundPhase.Reveal);
        Assert.Equal(RoundPhase.Reveal, firstRevealState.State?.Phase);
        var firstReveal = await timer.NextAsync(TimeSpan.FromSeconds(8));

        var firstResult = leaderboard.Read();
        Assert.Equal(0, firstResult.Sessions);
        Assert.Equal(0, firstResult.PlayerWins);
        Assert.Equal(0, firstResult.CrowdWins);
        firstReveal.Complete();
        await firstRound;

        var completedFirstResult = leaderboard.Read();
        Assert.Equal(1, completedFirstResult.Sessions);
        Assert.Equal(0, completedFirstResult.PlayerWins);
        Assert.Equal(1, completedFirstResult.CrowdWins);

        var secondRound = viewModel.StartRoundCommand.ExecuteAsync(null);
        var secondShow = await timer.NextAsync(TimeSpan.FromSeconds(5));
        var secondSession = await server.NextStateAsync(RoundPhase.ShowState);
        var secondSessionId = Assert.IsType<string>(secondSession.SessionId);
        secondShow.Complete();
        _ = await timer.NextAsync(TimeSpan.FromSeconds(45));
        await server.ReceiveAsync(CreateCrowdVote("CALL_BAIT_AND_COLLAPSE", secondSessionId));
        await server.ReceiveAsync(CreateCrowdVote("CALL_FORCE_OBJECTIVE", secondSessionId));
        viewModel.SelectCallCommand.Execute("CALL_RESET_SCALE");
        var secondReveal = await timer.NextAsync(TimeSpan.FromSeconds(8));

        var secondResult = leaderboard.Read();
        Assert.Equal(1, secondResult.Sessions);
        Assert.Equal(0, secondResult.PlayerWins);
        Assert.Equal(1, secondResult.CrowdWins);
        secondReveal.Complete();
        await secondRound;
        var completedSecondResult = leaderboard.Read();
        Assert.Equal(2, completedSecondResult.Sessions);
        Assert.Equal(0, completedSecondResult.PlayerWins);
        Assert.Equal(1, completedSecondResult.CrowdWins);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ConfirmedResetCancelsRoundAndKeepsCurrentFixture()
    {
        using var directory = new TemporaryDirectory();
        var leaderboard = new LeaderboardStore(directory.Path);
        leaderboard.RecordCompletedRound(playerWon: true, crowdWon: true);
        var (viewModel, timer, _) = CreateViewModel(leaderboardStore: leaderboard);
        var round = viewModel.StartRoundCommand.ExecuteAsync(null);
        var showState = await timer.NextAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(PlayerInputResult.Handled, viewModel.HandleKey(Key.R, KeyModifiers.None));
        Assert.True(viewModel.IsResetConfirmationPending);
        Assert.Equal(
            PlayerInputResult.Handled,
            viewModel.HandleKey(Key.R, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift));
        await viewModel.ConfirmResetCommand.ExecutionTask!;
        await round;

        Assert.True(showState.IsCanceled);
        Assert.Equal(RoundPhase.Idle, viewModel.CurrentPhase);
        Assert.Equal("S-0001", viewModel.CurrentFixture.Id);
        Assert.False(viewModel.IsResetConfirmationPending);
        Assert.Equal(0, leaderboard.Read().Sessions);
        Assert.Equal(0, leaderboard.Read().PlayerWins);
        Assert.Equal(0, leaderboard.Read().CrowdWins);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ConfirmedResetAfterRevealCompletionKeepsFixtureWhenPersistenceIsInFlight()
    {
        using var directory = new TemporaryDirectory();
        var leaderboard = new LeaderboardStore(directory.Path);
        _ = leaderboard.Read();
        var lockPath = Path.Combine(directory.Path, ".leaderboard.lock");
        var (viewModel, timer, _) = CreateViewModel(leaderboardStore: leaderboard);
        var round = viewModel.StartRoundCommand.ExecuteAsync(null);
        (await timer.NextAsync(TimeSpan.FromSeconds(5))).Complete();
        _ = await timer.NextAsync(TimeSpan.FromSeconds(45));
        viewModel.SelectCallCommand.Execute(viewModel.CurrentFixture.CallOptions[0]);
        var reveal = await timer.NextAsync(TimeSpan.FromSeconds(8));
        using var heldLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        reveal.Complete();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (viewModel.CurrentPhase != RoundPhase.Idle)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), timeout.Token);
        }

        await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token);
        var reset = viewModel.ConfirmResetAsync();
        Assert.False(reset.IsCompleted);
        heldLock.Dispose();
        await reset.WaitAsync(TimeSpan.FromSeconds(5));
        await round;

        Assert.Equal(RoundPhase.Idle, viewModel.CurrentPhase);
        Assert.Equal("S-0001", viewModel.CurrentFixture.Id);
        Assert.Equal(0, leaderboard.Read().Sessions);
        await viewModel.StopAsync();
    }

    [Fact]
    public void AccessibilityPreferencesStayWithinTheirApprovedBounds()
    {
        var (viewModel, _, _) = CreateViewModel();

        Assert.False(viewModel.IsHighContrast);
        Assert.Equal(1d, viewModel.TextScale);
        for (var index = 0; index < 20; index++)
        {
            viewModel.IncreaseTextSizeCommand.Execute(null);
        }

        Assert.Equal(2d, viewModel.TextScale);
        viewModel.IncreaseTextSizeCommand.Execute(null);
        Assert.Equal(2d, viewModel.TextScale);

        viewModel.IsHighContrast = true;
        Assert.True(viewModel.IsHighContrast);
        for (var index = 0; index < 20; index++)
        {
            viewModel.DecreaseTextSizeCommand.Execute(null);
        }

        Assert.Equal(1d, viewModel.TextScale);
        viewModel.DecreaseTextSizeCommand.Execute(null);
        Assert.Equal(1d, viewModel.TextScale);
    }

    [AvaloniaFact]
    public async Task PlayerWindowExposesFocusableAccessibilityControlsAndScaledLegalNotice()
    {
        var (viewModel, _, _) = CreateViewModel();
        var window = new MainWindow { DataContext = viewModel };
        window.Show();

        try
        {
            var highContrast = window.FindControl<Button>("HighContrastToggle");
            var decrease = window.FindControl<Button>("DecreaseTextSizeButton");
            var increase = window.FindControl<Button>("IncreaseTextSizeButton");
            var notice = window.FindControl<TextBlock>("RiotLegalNoticeText");
            var legalViewer = window.FindControl<ScrollViewer>("LegalNoticeViewer");

            Assert.NotNull(highContrast);
            Assert.True(highContrast.Focusable);
            Assert.True(highContrast.IsTabStop);
            Assert.Equal(viewModel.HighContrastAutomationName, AutomationProperties.GetName(highContrast));
            Assert.NotNull(decrease);
            Assert.True(decrease.Focusable);
            Assert.True(decrease.IsTabStop);
            Assert.NotNull(increase);
            Assert.True(increase.Focusable);
            Assert.True(increase.IsTabStop);
            Assert.NotNull(notice);
            Assert.True(notice.FontSize >= 14 * 96d / 72d);
            Assert.Contains("Option:", viewModel.CallOptions[0].ScreenReaderName, StringComparison.Ordinal);

            highContrast.Command!.Execute(highContrast.CommandParameter);
            Assert.True(viewModel.IsHighContrast);
            Assert.Contains("high-contrast", window.Classes);
            Assert.Equal(Color.Parse("#000000"), Assert.IsAssignableFrom<ISolidColorBrush>(window.Background).Color);
            Assert.Equal(Color.Parse("#00FFFF"), Assert.IsAssignableFrom<ISolidColorBrush>(highContrast.Background).Color);
            Assert.Equal(Color.Parse("#000000"), Assert.IsAssignableFrom<ISolidColorBrush>(highContrast.Foreground).Color);
            Assert.Equal(Color.Parse("#FFFF00"), Assert.IsAssignableFrom<ISolidColorBrush>(increase.Background).Color);
            Assert.Equal(Color.Parse("#000000"), Assert.IsAssignableFrom<ISolidColorBrush>(increase.Foreground).Color);
            highContrast.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.True(highContrast.IsFocused);
            Assert.Equal(new Thickness(4), highContrast.BorderThickness);
            increase.Command!.Execute(increase.CommandParameter);
            Assert.Equal(1.1d, viewModel.TextScale);
            Assert.Equal(19d * 1.1d, notice.FontSize, precision: 4);
            AccessibilityScreenshotCapture.Save(window, "player-high-contrast-110.png");

            Assert.NotNull(legalViewer);
            for (var index = 0; index < 9; index++)
            {
                increase.Command!.Execute(increase.CommandParameter);
            }

            Assert.Equal(2d, viewModel.TextScale);
            Assert.Equal(38d, notice.FontSize, precision: 4);
            Assert.Equal(ScrollBarVisibility.Auto, legalViewer.VerticalScrollBarVisibility);
        }
        finally
        {
            window.Close();
            await viewModel.StopAsync();
        }
    }

    [Fact]
    public async Task InactivityCancelsActiveRoundAndReturnsToIdle()
    {
        var (viewModel, timer, _) = CreateViewModel();
        viewModel.RegisterActivity();
        var inactivity = await timer.NextAsync(TimeSpan.FromSeconds(120));
        var round = viewModel.StartRoundCommand.ExecuteAsync(null);
        var showState = await timer.NextAsync(TimeSpan.FromSeconds(5));
        inactivity.Complete();
        await round;

        Assert.True(showState.IsCanceled);
        Assert.Equal(RoundPhase.Idle, viewModel.CurrentPhase);
        Assert.Equal("S-0001", viewModel.CurrentFixture.Id);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task BareKioskSwitchEnablesKioskConfiguration()
    {
        using var host = Program.CreateHostBuilder(["--kiosk"], AppContext.BaseDirectory).Build();
        await host.StartAsync();

        Assert.True(host.Services.GetRequiredService<IOptions<AppOptions>>().Value.Kiosk);
        await host.StopAsync();
    }

    [AvaloniaFact]
    public async Task RevealViewShowsUnclosableDisclaimerAtFourteenPointsOrLarger()
    {
        var (viewModel, _, controller) = CreateViewModel();
        controller.TransitionTo(RoundPhase.ShowState);
        controller.TransitionTo(RoundPhase.Decision);
        controller.TransitionTo(RoundPhase.Reveal);
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        var disclaimer = window.FindControl<TextBlock>("RevealDisclaimerText");

        Assert.NotNull(disclaimer);
        Assert.Equal(viewModel.RevealDisclaimer, disclaimer.Text);
        Assert.True(disclaimer.FontSize >= 14 * 96d / 72d);
        Assert.True(disclaimer.IsVisible);

        window.Close();
        await viewModel.StopAsync();
    }

    [AvaloniaFact]
    public async Task RiotLegalNoticeIsExactReadableAccessibleAndPersistent()
    {
        const string expectedNotice = "C9 CommsClock isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games, and all associated properties are trademarks or registered trademarks of Riot Games, Inc.";
        var (viewModel, _, controller) = CreateViewModel();
        var window = new MainWindow { DataContext = viewModel };
        window.Show();

        try
        {
            var heading = window.FindControl<TextBlock>("AboutLegalHeadingText");
            var notice = window.FindControl<TextBlock>("RiotLegalNoticeText");

            Assert.NotNull(heading);
            Assert.Equal("About / Legal", heading.Text);
            Assert.True(heading.IsVisible);
            Assert.NotNull(notice);
            Assert.Equal(expectedNotice, notice.Text);
            Assert.True(notice.FontSize >= 14 * 96d / 72d);
            Assert.True(notice.Focusable);
            Assert.True(notice.IsTabStop);
            Assert.Equal(expectedNotice, AutomationProperties.GetName(notice));
            Assert.True(notice.IsVisible);

            controller.TransitionTo(RoundPhase.ShowState);
            Assert.True(notice.IsVisible);
            controller.TransitionTo(RoundPhase.Decision);
            Assert.True(notice.IsVisible);
            controller.TransitionTo(RoundPhase.Reveal);
            Assert.True(notice.IsVisible);
        }
        finally
        {
            window.Close();
            await viewModel.StopAsync();
        }
    }

    [AvaloniaFact]
    public async Task DecisionViewRendersAllFourCallOptions()
    {
        var (viewModel, _, controller) = CreateViewModel();
        controller.TransitionTo(RoundPhase.ShowState);
        controller.TransitionTo(RoundPhase.Decision);
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        var callOptions = window.FindControl<ItemsControl>("CallOptionsList");

        Assert.NotNull(callOptions);
        Assert.Same(viewModel.CallOptions, callOptions.ItemsSource);
        Assert.Equal(4, callOptions.Items.Count);
        Assert.True(callOptions.IsVisible);

        window.Close();
        await viewModel.StopAsync();
    }

    [AvaloniaFact]
    public async Task KioskWindowRejectsOrdinaryCloseAndAllowsStaffExitChord()
    {
        var (viewModel, _, _) = CreateViewModel(kiosk: true);
        var window = new MainWindow { DataContext = viewModel };
        window.Show();

        Assert.True(viewModel.ShouldCancelWindowClose);
        window.Close();
        Assert.True(window.IsVisible);
        Assert.Equal(
            PlayerInputResult.Exit,
            viewModel.HandleKey(Key.Q, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift));
        Assert.False(viewModel.ShouldCancelWindowClose);
        window.Close();

        Assert.False(window.IsVisible);
        await viewModel.StopAsync();
    }

    private static (PlayerViewModel ViewModel, ManualRoundTimer Timer, RoundController Controller) CreateViewModel(
        bool kiosk = false,
        LeaderboardStore? leaderboardStore = null,
        PlayerCrowdCoordinator? crowdCoordinator = null)
    {
        var (dataset, options, strings, timer) = LoadInputs(kiosk);
        var roundController = new RoundController(NullLogger<RoundController>.Instance, timer);
        var viewModel = new PlayerViewModel(
            dataset,
            options,
            strings,
            roundController,
            timer,
            crowdCoordinator,
            leaderboardStore: leaderboardStore);
        return (viewModel, timer, roundController);
    }

    private static (DatasetLoadResult Dataset, AppOptions Options, EnglishStrings Strings, ManualRoundTimer Timer) LoadInputs(
        bool kiosk = false)
    {
        var dataDirectory = Path.Combine(AppContext.BaseDirectory, "data");
        var dataset = new DatasetLoader().Load(dataDirectory, (_, _) => { });
        var strings = EnglishStrings.Load(Path.Combine(AppContext.BaseDirectory, "locales", "en.json"));
        var options = new AppOptions { Kiosk = kiosk, SessionIdleSec = 120 };
        return (dataset, options, strings, new ManualRoundTimer());
    }

    private sealed class ManualRoundTimer : IRoundTimer
    {
        private readonly Channel<DelayRequest> _requests = Channel.CreateUnbounded<DelayRequest>();
        private readonly List<DelayRequest> _unmatched = [];
        private readonly object _sync = new();

        public Task DelayAsync(TimeSpan duration, CancellationToken cancellationToken)
        {
            var request = new DelayRequest(duration);
            _requests.Writer.TryWrite(request);
            return request.WaitAsync(cancellationToken);
        }

        public async Task<DelayRequest> NextAsync(TimeSpan duration)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (true)
            {
                lock (_sync)
                {
                    var index = _unmatched.FindIndex(request => request.Duration == duration);
                    if (index >= 0)
                    {
                        var request = _unmatched[index];
                        _unmatched.RemoveAt(index);
                        return request;
                    }
                }

                var next = await _requests.Reader.ReadAsync(timeout.Token);
                if (next.Duration == duration)
                {
                    return next;
                }

                lock (_sync)
                {
                    _unmatched.Add(next);
                }
            }
        }
    }

    private static IpcEnvelope CreateCrowdVote(string callId, string sessionId)
    {
        return new IpcEnvelope(IpcEnvelope.CurrentProtocolVersion, null, new[] { callId }, null, sessionId);
    }

    private sealed class CapturingPlayerIpcServer : IPlayerIpcServer
    {
        private readonly Channel<IpcEnvelope> _published = Channel.CreateUnbounded<IpcEnvelope>();

        public bool IsConnected { get; private set; }

        public event Func<IpcEnvelope, CancellationToken, Task>? EnvelopeReceived;

        public event Action<bool>? ConnectionStateChanged;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task PublishAsync(IpcEnvelope envelope, CancellationToken cancellationToken)
        {
            _published.Writer.TryWrite(envelope);
            return Task.CompletedTask;
        }

        public async Task<IpcEnvelope> NextStateAsync(RoundPhase phase)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (true)
            {
                var envelope = await _published.Reader.ReadAsync(timeout.Token);
                if (envelope.State?.Phase == phase)
                {
                    return envelope;
                }
            }
        }

        public async Task ReceiveAsync(IpcEnvelope envelope)
        {
            var handlers = EnvelopeReceived;
            if (handlers is null)
            {
                return;
            }

            foreach (var handler in handlers.GetInvocationList().Cast<Func<IpcEnvelope, CancellationToken, Task>>())
            {
                await handler(envelope, CancellationToken.None);
            }
        }

        public void SetConnected(bool connected)
        {
            IsConnected = connected;
            ConnectionStateChanged?.Invoke(connected);
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }

    private sealed class DelayRequest(TimeSpan duration)
    {
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TimeSpan Duration { get; } = duration;

        public bool IsCanceled => _completion.Task.IsCanceled;

        public void Complete()
        {
            _completion.TrySetResult();
        }

        public async Task WaitAsync(CancellationToken cancellationToken)
        {
            using var registration = cancellationToken.Register(() => _completion.TrySetCanceled(cancellationToken));
            await _completion.Task;
        }
    }
}