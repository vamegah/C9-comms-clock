namespace C9CommsClock.Service;

public interface IRoundTimer
{
    Task DelayAsync(TimeSpan duration, CancellationToken cancellationToken);
}

public sealed class SystemRoundTimer : IRoundTimer
{
    public Task DelayAsync(TimeSpan duration, CancellationToken cancellationToken)
    {
        return Task.Delay(duration, cancellationToken);
    }
}