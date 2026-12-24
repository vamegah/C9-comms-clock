namespace C9CommsClock.Data;

public sealed class FoundationException : Exception
{
    public FoundationException(string code, int exitCode, string checkId, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        ExitCode = exitCode;
        CheckId = checkId;
    }

    public string Code { get; }

    public int ExitCode { get; }

    public string CheckId { get; }
}