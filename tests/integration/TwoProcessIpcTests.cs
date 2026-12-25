using System.Diagnostics;
using C9CommsClock.Adapter;
using C9CommsClock.Core;
using C9CommsClock.Data;
using C9CommsClock.Service;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class TwoProcessIpcTests
{
    [Fact]
    public async Task CrowdPeerProcessReceivesStateAndSendsVote()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var pipeName = $"c9-commsclock-{Guid.NewGuid():N}";
        var receivedVote = new TaskCompletionSource<IpcEnvelope>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new NamedPipePlayerServer(pipeName, NullLogger<NamedPipePlayerServer>.Instance);
        server.EnvelopeReceived += (envelope, _) =>
        {
            if (envelope.Votes is not null)
            {
                receivedVote.TrySetResult(envelope);
            }

            return Task.CompletedTask;
        };
        await server.PublishAsync(CreateStateEnvelope("round-1", RoundPhase.Decision), timeout.Token);
        await server.StartAsync(timeout.Token);

        using var peer = Process.Start(CreatePeerStartInfo(pipeName));
        Assert.NotNull(peer);
        var outputTask = peer.StandardOutput.ReadToEndAsync();
        var errorTask = peer.StandardError.ReadToEndAsync();

        var vote = await receivedVote.Task.WaitAsync(timeout.Token);
        await peer.WaitForExitAsync(timeout.Token);

        var standardOutput = await outputTask;
        var standardError = await errorTask;
        Assert.True(
            peer.ExitCode == 0,
            $"Expected IPC peer exit 0, received {peer.ExitCode}. stdout: {standardOutput} stderr: {standardError}");
        Assert.Contains("VOTE_SENT", standardOutput);
        Assert.Empty(standardError);
        Assert.Equal("round-1", vote.SessionId);
        Assert.Equal(new[] { "CALL_TRADE_SIDE" }, vote.Votes);
    }

    private static ProcessStartInfo CreatePeerStartInfo(string pipeName)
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
        if (!File.Exists(peerAssembly))
        {
            throw new FileNotFoundException("The IPC test peer assembly was not built.", peerAssembly);
        }

        var startInfo = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add("exec");
        startInfo.ArgumentList.Add(peerAssembly);
        startInfo.ArgumentList.Add(pipeName);
        return startInfo;
    }

    private static IpcEnvelope CreateStateEnvelope(string sessionId, RoundPhase phase)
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
}