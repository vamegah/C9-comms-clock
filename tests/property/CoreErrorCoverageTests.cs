using C9CommsClock.Core;
using Xunit;

namespace C9CommsClock.Tests.Property;

public sealed class CoreErrorCoverageTests
{
    [Fact]
    public void ErrorTypesRetainTheirHierarchyMessagesAndInnerExceptions()
    {
        var cause = new InvalidOperationException("cause");
        CommsClockError[] errors =
        [
            new ConfigError("config", cause),
            new DataIntegrityError("data", cause),
            new InsufficientDataError("insufficient", cause),
            new NotFoundError("not found", cause),
            new ValidationError("validation", cause)
        ];
        var messages = new[] { "config", "data", "insufficient", "not found", "validation" };

        Assert.Equal("C9-CONFIG-006", ConfigError.ErrorCode);
        Assert.Equal("C9-DATA-001", DataIntegrityError.ErrorCode);
        Assert.Collection(errors,
            error => AssertError(error, messages[0], cause),
            error => AssertError(error, messages[1], cause),
            error => AssertError(error, messages[2], cause),
            error => AssertError(error, messages[3], cause),
            error => AssertError(error, messages[4], cause));
    }

    private static void AssertError(CommsClockError error, string message, Exception cause)
    {
        Assert.Equal(message, error.Message);
        Assert.Same(cause, error.InnerException);
    }
}