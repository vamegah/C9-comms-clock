using C9CommsClock.Data;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class SessionFileRetryTests
{
    [Fact]
    public void SharingViolationRetriesAndReturnsSuccessfulOperationResult()
    {
        var attempts = 0;

        var result = SessionFileRetry.Execute(() =>
        {
            if (Interlocked.Increment(ref attempts) < 3)
            {
                throw new SimulatedSharingViolationException();
            }

            return "session-written";
        });

        Assert.Equal("session-written", result);
        Assert.Equal(3, attempts);
    }

    [Fact]
    public void NonSharingIOExceptionIsNotRetried()
    {
        var attempts = 0;
        var expected = new IOException("non-sharing I/O failure");

        var actual = Assert.Throws<IOException>(() => SessionFileRetry.Execute<int>(() =>
        {
            attempts++;
            throw expected;
        }));

        Assert.Same(expected, actual);
        Assert.Equal(1, attempts);
    }

    [Fact]
    public void SharingViolationAfterRetryLimitPropagatesOriginalException()
    {
        var attempts = 0;
        var expected = new SimulatedSharingViolationException();

        var actual = Assert.Throws<SimulatedSharingViolationException>(() => SessionFileRetry.Execute<int>(() =>
        {
            attempts++;
            throw expected;
        }));

        Assert.Same(expected, actual);
        Assert.Equal(6, attempts);
    }

    private sealed class SimulatedSharingViolationException : IOException
    {
        public SimulatedSharingViolationException()
            : base("simulated Windows sharing violation")
        {
            HResult = unchecked((int)0x80070020);
        }
    }
}