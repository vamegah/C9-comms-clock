namespace C9CommsClock.Core;

public abstract class CommsClockError : Exception
{
    protected CommsClockError(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class ConfigError : CommsClockError
{
    public const string ErrorCode = "C9-CONFIG-006";

    public ConfigError(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class DataIntegrityError : CommsClockError
{
    public const string ErrorCode = "C9-DATA-001";

    public DataIntegrityError(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class InsufficientDataError : CommsClockError
{
    public InsufficientDataError(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class NotFoundError : CommsClockError
{
    public NotFoundError(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public sealed class ValidationError : CommsClockError
{
    public ValidationError(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}