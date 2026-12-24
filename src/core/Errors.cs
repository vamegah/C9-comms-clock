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

public sealed class InvalidTransitionError : CommsClockError
{
    public const string ErrorCode = "C9-STATE-001";

    public InvalidTransitionError(string currentState, string requestedState)
        : base($"Transition from {currentState} to {requestedState} is not allowed.")
    {
        CurrentState = currentState;
        RequestedState = requestedState;
    }

    public string Code => ErrorCode;

    public string CurrentState { get; }

    public string RequestedState { get; }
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