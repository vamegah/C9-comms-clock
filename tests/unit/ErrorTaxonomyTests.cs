using C9CommsClock.Core;

namespace C9CommsClock.Tests.Unit;

public static class ErrorTaxonomyTests
{
    public static void RunAll()
    {
        ConfigErrorUsesSpecifiedCode();
        DataIntegrityErrorUsesSpecifiedCode();
        RemainingErrorsAreInTheHierarchy();
        ErrorsPreserveMessagesAndInnerExceptions();
    }

    private static void ConfigErrorUsesSpecifiedCode()
    {
        Assert(ConfigError.ErrorCode == "C9-CONFIG-006", "ConfigError must use the specified code.");
        AssertErrorHierarchy(new ConfigError("Missing design rationale"), "ConfigError must be in the error hierarchy.");
    }

    private static void DataIntegrityErrorUsesSpecifiedCode()
    {
        Assert(DataIntegrityError.ErrorCode == "C9-DATA-001", "DataIntegrityError must use the specified code.");
        AssertErrorHierarchy(new DataIntegrityError("Checksum mismatch"), "DataIntegrityError must be in the error hierarchy.");
    }

    private static void RemainingErrorsAreInTheHierarchy()
    {
        AssertErrorHierarchy(new InsufficientDataError("Insufficient support"), "InsufficientDataError must be in the error hierarchy.");
        AssertErrorHierarchy(new NotFoundError("Requested item was not found"), "NotFoundError must be in the error hierarchy.");
        AssertErrorHierarchy(new ValidationError("Input is invalid"), "ValidationError must be in the error hierarchy.");
    }

    private static void ErrorsPreserveMessagesAndInnerExceptions()
    {
        var cause = new InvalidOperationException("Underlying failure");
        var configError = new ConfigError("Missing design metadata", cause);
        var dataIntegrityError = new DataIntegrityError("Invalid dataset checksum", cause);

        Assert(configError.Message == "Missing design metadata", "ConfigError must preserve its message.");
        Assert(ReferenceEquals(configError.InnerException, cause), "ConfigError must preserve its inner exception.");
        Assert(dataIntegrityError.Message == "Invalid dataset checksum", "DataIntegrityError must preserve its message.");
        Assert(ReferenceEquals(dataIntegrityError.InnerException, cause), "DataIntegrityError must preserve its inner exception.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertErrorHierarchy(Exception error, string message)
    {
        Assert(error is CommsClockError, message);
    }
}