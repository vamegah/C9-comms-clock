using C9CommsClock.Adapter;
using C9CommsClock.Service;
using Microsoft.Extensions.Logging.Abstractions;

namespace C9CommsClock.IpcPeer;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length != 1)
        {
            return 2;
        }

        using var lifetime = new CancellationTokenSource();
        var voteSent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var client = new NamedPipeCrowdClient(args[0], NullLogger<NamedPipeCrowdClient>.Instance);
        client.EnvelopeReceived += async (envelope, cancellationToken) =>
        {
            if (envelope.State?.Phase != C9CommsClock.Core.RoundPhase.Decision)
            {
                return;
            }

            var vote = new IpcEnvelope(
                IpcEnvelope.CurrentProtocolVersion,
                null,
                new[] { "CALL_TRADE_SIDE" },
                null,
                envelope.SessionId);
            if (await client.SendAsync(vote, cancellationToken))
            {
                Console.WriteLine("VOTE_SENT");
                voteSent.TrySetResult(true);
                lifetime.Cancel();
            }
        };

        await client.StartAsync(lifetime.Token);
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, lifetime.Token);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }

        return voteSent.Task.IsCompletedSuccessfully ? 0 : 1;
    }
}