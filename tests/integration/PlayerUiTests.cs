using System.Threading.Channels;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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
        var (viewModel, timer, _) = CreateViewModel();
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
        reveal.Complete();
        await round;

        Assert.Equal(RoundPhase.Idle, viewModel.CurrentPhase);
        Assert.Equal("S-0002", viewModel.CurrentFixture.Id);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task DecisionTimeoutShowsNoCallWithoutScoringAndAdvancesAfterReveal()
    {
        var (viewModel, timer, _) = CreateViewModel();
        var round = viewModel.StartRoundCommand.ExecuteAsync(null);
        (await timer.NextAsync(TimeSpan.FromSeconds(5))).Complete();
        var decision = await timer.NextAsync(TimeSpan.FromSeconds(45));
        decision.Complete();
        var reveal = await timer.NextAsync(TimeSpan.FromSeconds(8));

        Assert.Equal(RoundPhase.Reveal, viewModel.CurrentPhase);
        Assert.Null(viewModel.SelectedCallId);
        Assert.Equal("NO CALL SELECTED", viewModel.ResultMessage);
        reveal.Complete();
        await round;

        Assert.Equal("S-0002", viewModel.CurrentFixture.Id);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ConfirmedResetCancelsRoundAndKeepsCurrentFixture()
    {
        var (viewModel, timer, _) = CreateViewModel();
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
        await viewModel.StopAsync();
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
        bool kiosk = false)
    {
        var (dataset, options, strings, timer) = LoadInputs(kiosk);
        var roundController = new RoundController(NullLogger<RoundController>.Instance, timer);
        var viewModel = new PlayerViewModel(dataset, options, strings, roundController, timer);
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