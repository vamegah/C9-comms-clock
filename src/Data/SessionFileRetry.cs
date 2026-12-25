namespace C9CommsClock.Data;

public static class SessionFileRetry
{
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMilliseconds(100),
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromMilliseconds(400),
        TimeSpan.FromMilliseconds(800),
        TimeSpan.FromMilliseconds(1600)
    ];

    private const int SharingViolationHResult = unchecked((int)0x80070020);

    public static void Execute(Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        Execute(() =>
        {
            operation();
            return true;
        });
    }

    public static T Execute<T>(Func<T> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return operation();
            }
            catch (IOException exception) when (
                exception.HResult == SharingViolationHResult
                && attempt < RetryDelays.Length)
            {
                Thread.Sleep(RetryDelays[attempt]);
            }
        }
    }
}