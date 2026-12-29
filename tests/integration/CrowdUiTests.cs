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
using C9CommsClock.Core;
using C9CommsClock.Data;
using C9CommsClock.Service;
using C9CommsClock.UI;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class CrowdUiTests
{
    [Fact]
    public void CrowdModeSwitchIsAcceptedByTheHostBuilder()
    {
        using var host = Program.CreateHostBuilder(["--crowd"], AppContext.BaseDirectory).Build();
        Assert.NotNull(host);
    }

    [AvaloniaFact]
    public async Task CrowdVotesOnlyDuringDecisionAndMapsKeysToCallIds()
    {
        var client = new FakeCrowdIpcClient();
        var viewModel = new CrowdViewModel(client, LoadStrings());
        await viewModel.StartAsync(CancellationToken.None);
        client.SetConnected(true);
        await client.DeliverAsync(CreateState("round-1", RoundPhase.ShowState));

        Assert.False(viewModel.CanVote);
        Assert.Equal("SYNTHETIC | c9-synthetic-2026 | n=120", viewModel.DatasetLabel);
        Assert.Equal("Minute: 24", viewModel.MinuteDisplay);
        Assert.Equal("Gold difference: -1800", viewModel.GoldDifferenceDisplay);
        Assert.Equal("Objectives US / THEM: 1 / 2", viewModel.ObjectivesDisplay);
        Assert.Equal("Alive US / THEM: 4 / 3", viewModel.AliveDisplay);
        Assert.Equal("Map zone: River", viewModel.MapZoneDisplay);
        Assert.Equal("Votes", viewModel.VoteCountLabel);
        Assert.Equal("Percent", viewModel.VotePercentageLabel);
        Assert.All(viewModel.CallOptions, option => Assert.Equal("INSUFFICIENT DATA", option.Percentage));
        Assert.False(viewModel.HandleKey(Key.D1));

        await client.DeliverAsync(CreateState("round-1", RoundPhase.Decision));
        Assert.True(viewModel.CanVote);
        Assert.True(viewModel.HandleKey(Key.D1));
        var vote = await client.Sent.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(new[] { "CALL_BAIT_AND_COLLAPSE" }, vote.Votes);
        Assert.Equal("round-1", vote.SessionId);
        Assert.False(viewModel.HandleKey(Key.D5));

        await client.DeliverAsync(CreateState("round-1", RoundPhase.Reveal));
        Assert.False(viewModel.CanVote);
        Assert.False(viewModel.HandleKey(Key.D2));
        await viewModel.StopAsync();
    }

    [AvaloniaFact]
    public async Task CrowdWindowDisplaysFourOptionsAndTallyPercentages()
    {
        var client = new FakeCrowdIpcClient();
        var viewModel = new CrowdViewModel(client, LoadStrings());
        client.SetConnected(true);
        await client.DeliverAsync(CreateState("round-1", RoundPhase.Decision));
        await client.DeliverAsync(new IpcEnvelope(
            IpcEnvelope.CurrentProtocolVersion,
            null,
            null,
            new[]
            {
                new VoteTally("CALL_BAIT_AND_COLLAPSE", 0, "0%"),
                new VoteTally("CALL_FORCE_OBJECTIVE", 1, "33.33%"),
                new VoteTally("CALL_RESET_SCALE", 0, "0%"),
                new VoteTally("CALL_TRADE_SIDE", 2, "66.67%")
            },
            "round-1"));
        var window = new CrowdWindow { DataContext = viewModel };
        window.Show();

        var options = window.FindControl<ItemsControl>("CrowdOptionsList");
        Assert.NotNull(options);
        Assert.Equal(4, options.Items.Count);
        Assert.Equal("0%", viewModel.CallOptions[0].Percentage);
        Assert.Equal("33.33%", viewModel.CallOptions[1].Percentage);
        Assert.Equal("0%", viewModel.CallOptions[2].Percentage);
        Assert.Equal("Option 1: CALL_BAIT_AND_COLLAPSE", viewModel.CallOptions[0].ScreenReaderName);

        window.Close();
        await viewModel.StopAsync();
    }

    [Fact]
    public void CrowdAccessibilityPreferencesStayWithinTheirApprovedBounds()
    {
        var viewModel = new CrowdViewModel(new FakeCrowdIpcClient(), LoadStrings());

        Assert.False(viewModel.IsHighContrast);
        Assert.Equal(1d, viewModel.TextScale);
        for (var index = 0; index < 20; index++)
        {
            viewModel.IncreaseTextSizeCommand.Execute(null);
        }

        Assert.Equal(2d, viewModel.TextScale);
        viewModel.IsHighContrast = true;
        Assert.True(viewModel.IsHighContrast);
        for (var index = 0; index < 20; index++)
        {
            viewModel.DecreaseTextSizeCommand.Execute(null);
        }

        Assert.Equal(1d, viewModel.TextScale);
    }

    [AvaloniaFact]
    public async Task CrowdWindowExposesAccessiblePreferencesAndAggregateLeaderboard()
    {
        using var directory = new TemporaryDirectory();
        var leaderboard = new LeaderboardStore(directory.Path);
        leaderboard.RecordCompletedRound(playerWon: true, crowdWon: false);
        leaderboard.RecordCompletedRound(playerWon: false, crowdWon: true);
        var client = new FakeCrowdIpcClient();
        var viewModel = new CrowdViewModel(client, LoadStrings(), leaderboard);
        await viewModel.StartAsync(CancellationToken.None);
        client.SetConnected(true);
        await client.DeliverAsync(CreateState("round-1", RoundPhase.Decision));
        var window = new CrowdWindow { DataContext = viewModel };
        window.Show();

        try
        {
            var highContrast = window.FindControl<Button>("HighContrastToggle");
            var decrease = window.FindControl<Button>("DecreaseTextSizeButton");
            var increase = window.FindControl<Button>("IncreaseTextSizeButton");
            var leaderboardText = window.FindControl<TextBlock>("CrowdLeaderboardDisplay");

            Assert.NotNull(highContrast);
            Assert.True(highContrast.Focusable);
            Assert.True(highContrast.IsTabStop);
            Assert.Equal(viewModel.HighContrastAutomationName, AutomationProperties.GetName(highContrast));
            Assert.NotNull(decrease);
            Assert.True(decrease.IsTabStop);
            Assert.NotNull(increase);
            Assert.True(increase.IsTabStop);
            Assert.NotNull(leaderboardText);
            Assert.Equal("PRO 1 : 1 CROWD", leaderboardText.Text);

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
            Assert.Equal(22d, viewModel.CallOptions[0].FontSize, precision: 4);
            AccessibilityScreenshotCapture.Save(window, "crowd-high-contrast-110.png");
            for (var index = 0; index < 9; index++)
            {
                increase.Command!.Execute(increase.CommandParameter);
            }

            Assert.Equal(2d, viewModel.TextScale);
            Assert.Equal(40d, viewModel.CallOptions[0].FontSize, precision: 4);

            leaderboard.RecordCompletedRound(playerWon: true, crowdWon: false);
            await client.DeliverAsync(CreateState("round-2", RoundPhase.Idle));
            Assert.Equal("PRO 2 : 1 CROWD", viewModel.LeaderboardDisplay);
        }
        finally
        {
            window.Close();
            await viewModel.StopAsync();
        }
    }

    private static EnglishStrings LoadStrings()
    {
        return EnglishStrings.Load(Path.Combine(AppContext.BaseDirectory, "locales", "en.json"));
    }

    private static IpcEnvelope CreateState(string sessionId, RoundPhase phase)
    {
        var fixture = new FixtureState(
            "S-0001",
            24,
            -1800,
            1,
            2,
            "River",
            4,
            3,
            new[] { "CALL_BAIT_AND_COLLAPSE", "CALL_FORCE_OBJECTIVE", "CALL_RESET_SCALE", "CALL_TRADE_SIDE" },
            new FixtureBaseline(0.2413, "CALL_TRADE_SIDE"),
            new Dictionary<string, double>(),
            true);
        return new IpcEnvelope(
            IpcEnvelope.CurrentProtocolVersion,
            new CrowdStateSnapshot(phase, fixture, "c9-synthetic-2026", 120, true),
            null,
            null,
            sessionId);
    }

    private sealed class FakeCrowdIpcClient : ICrowdIpcClient
    {
        public Channel<IpcEnvelope> Sent { get; } = Channel.CreateUnbounded<IpcEnvelope>();

        public bool IsConnected { get; private set; }

        public event Func<IpcEnvelope, CancellationToken, Task>? EnvelopeReceived;

        public event Action<bool>? ConnectionStateChanged;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task<bool> SendAsync(IpcEnvelope envelope, CancellationToken cancellationToken)
        {
            return Task.FromResult(IsConnected && Sent.Writer.TryWrite(envelope));
        }

        public async Task DeliverAsync(IpcEnvelope envelope)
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
}