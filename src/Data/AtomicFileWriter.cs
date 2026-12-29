using System.Runtime.ExceptionServices;

namespace C9CommsClock.Data;

public static class AtomicFileWriter
{
    private const int WindowsSharingViolationHResult = unchecked((int)0x80070020);
    private static readonly TimeSpan[] SharingViolationBackoff =
    [
        TimeSpan.FromMilliseconds(100),
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromMilliseconds(400),
        TimeSpan.FromMilliseconds(800),
        TimeSpan.FromMilliseconds(1600)
    ];

    public static void Write(string filePath, Action<Stream> writeContents)
    {
        WriteCore(
            filePath,
            writeContents,
            (temporaryPath, targetPath) => File.Move(temporaryPath, targetPath, overwrite: true),
            File.Delete,
            retrySharingViolation: true);
    }

    internal static void WriteWithoutSharingViolationRetries(string filePath, Action<Stream> writeContents)
    {
        WriteWithoutSharingViolationRetries(
            filePath,
            writeContents,
            (temporaryPath, targetPath) => File.Move(temporaryPath, targetPath, overwrite: true),
            File.Delete);
    }

    internal static void WriteWithoutSharingViolationRetries(
        string filePath,
        Action<Stream> writeContents,
        Action<string, string> moveFile,
        Action<string> deleteFile)
    {
        WriteCore(
            filePath,
            writeContents,
            moveFile,
            deleteFile,
            retrySharingViolation: false);
    }

    internal static void Write(
        string filePath,
        Action<Stream> writeContents,
        Action<string, string> moveFile,
        Action<string> deleteFile)
    {
        WriteCore(filePath, writeContents, moveFile, deleteFile, retrySharingViolation: true);
    }

    private static void WriteCore(
        string filePath,
        Action<Stream> writeContents,
        Action<string, string> moveFile,
        Action<string> deleteFile,
        bool retrySharingViolation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(writeContents);
        ArgumentNullException.ThrowIfNull(moveFile);
        ArgumentNullException.ThrowIfNull(deleteFile);

        var fullPath = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(fullPath)!;
        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");

        Exception? writeFailure = null;
        try
        {
            Directory.CreateDirectory(directory);
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 4096,
                       FileOptions.WriteThrough))
            {
                writeContents(stream);
                stream.Flush(flushToDisk: true);
            }

            RunFileOperation(() => moveFile(temporaryPath, fullPath), retrySharingViolation);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            writeFailure = new AtomicWriteException("Atomic file replacement failed; no partial target was published.", exception);
        }
        catch (Exception exception)
        {
            writeFailure = exception;
        }

        if (File.Exists(temporaryPath))
        {
            try
            {
                RunFileOperation(() => deleteFile(temporaryPath), retrySharingViolation);
            }
            catch (Exception cleanupException) when (cleanupException is IOException or UnauthorizedAccessException)
            {
                writeFailure = writeFailure is null
                    ? new AtomicWriteException("Temporary file cleanup failed; the prior target was preserved.", cleanupException)
                    : new AtomicWriteException(
                        "Atomic replacement and temporary-file cleanup failed; the prior target was preserved.",
                        new AggregateException(writeFailure, cleanupException));
            }
        }

        if (writeFailure is not null)
        {
            ExceptionDispatchInfo.Capture(writeFailure).Throw();
        }
    }

    private static void RunFileOperation(Action operation, bool retrySharingViolation)
    {
        if (retrySharingViolation)
        {
            RetrySharingViolation(operation);
        }
        else
        {
            operation();
        }
    }

    private static void RetrySharingViolation(Action operation)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                operation();
                return;
            }
            catch (IOException exception) when (
                exception.HResult == WindowsSharingViolationHResult
                && attempt < SharingViolationBackoff.Length)
            {
                Thread.Sleep(SharingViolationBackoff[attempt]);
            }
        }
    }
}

public sealed class AtomicWriteException : IOException
{
    public const string ErrorCode = "C9-STORAGE-001";

    public AtomicWriteException(string message, Exception innerException)
        : base(message, innerException)
    {
        HResult = innerException is AggregateException aggregate && aggregate.InnerExceptions.Count > 0
            ? aggregate.InnerExceptions[0].HResult
            : innerException.HResult;
    }
}