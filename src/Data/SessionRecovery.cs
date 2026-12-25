using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using C9CommsClock.Core;
using Microsoft.Extensions.Logging;

namespace C9CommsClock.Data;

public sealed class SessionRecovery
{
    public const string StaleSessionCode = "C9-STATE-002";

    private readonly ILogger<SessionRecovery> _logger;

    public SessionRecovery(ILogger<SessionRecovery> logger)
    {
        _logger = logger;
    }

    public SessionLease Acquire(string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        var lockPath = Path.Combine(dataDirectory, "session.lock");
        var sessionPath = Path.Combine(dataDirectory, "session.json");

        if (File.Exists(lockPath))
        {
            var existingLock = ReadLockRecord(lockPath);
            if (IsOwnerRunning(existingLock))
            {
                return SessionLease.Unowned(_logger);
            }

            SessionFileRetry.Execute(() => RotatePreviousSession(sessionPath));
            SessionFileRetry.Execute(() => File.Delete(lockPath));
            _logger.LogWarning("{event} {Code} {state}", "RECOVERED", StaleSessionCode, RoundPhase.Idle.ToString());
        }

        using var process = Process.GetCurrentProcess();
        var currentLock = new SessionLockRecord(
            process.Id,
            new DateTimeOffset(process.StartTime.ToUniversalTime()));
        var lockStream = SessionFileRetry.Execute(() => CreateLockFile(lockPath, currentLock));

        try
        {
            SessionFileRetry.Execute(() => WriteIdleSession(sessionPath));
            return SessionLease.Owned(lockPath, lockStream, currentLock, _logger);
        }
        catch
        {
            lockStream.Dispose();
            if (File.Exists(lockPath) && IsSameOwner(ReadLockRecord(lockPath), currentLock))
            {
                File.Delete(lockPath);
            }

            throw;
        }
    }

    internal static SessionLockRecord ReadLockRecord(string lockPath)
    {
        try
        {
            using var stream = File.OpenRead(lockPath);
            var record = JsonSerializer.Deserialize<SessionLockRecord>(stream)
                ?? throw new InvalidDataException("The session lock record is empty.");
            if (record.ProcessId <= 0 || record.ProcessStartedAtUtc == default)
            {
                throw new InvalidDataException("The session lock record is missing valid owner metadata.");
            }

            return record;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The session lock record is invalid.", exception);
        }
    }

    internal static bool IsSameOwner(SessionLockRecord left, SessionLockRecord right)
    {
        return left.ProcessId == right.ProcessId
            && Math.Abs((left.ProcessStartedAtUtc - right.ProcessStartedAtUtc).TotalSeconds) <= 1;
    }

    private static bool IsOwnerRunning(SessionLockRecord lockRecord)
    {
        if (lockRecord.ProcessId <= 0)
        {
            return false;
        }

        try
        {
            using var process = Process.GetProcessById(lockRecord.ProcessId);
            var actualStart = new DateTimeOffset(process.StartTime.ToUniversalTime());
            return Math.Abs((actualStart - lockRecord.ProcessStartedAtUtc).TotalSeconds) <= 1;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (Win32Exception)
        {
            return true;
        }
    }

    private static FileStream CreateLockFile(string lockPath, SessionLockRecord lockRecord)
    {
        var directory = Path.GetDirectoryName(lockPath)!;
        var temporaryPath = Path.Combine(directory, $"session.lock.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 4096,
                       FileOptions.WriteThrough))
            {
                JsonSerializer.Serialize(stream, lockRecord);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, lockPath);
            try
            {
                return new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            }
            catch
            {
                if (File.Exists(lockPath) && IsSameOwner(ReadLockRecord(lockPath), lockRecord))
                {
                    File.Delete(lockPath);
                }

                throw;
            }
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static void RotatePreviousSession(string sessionPath)
    {
        if (!File.Exists(sessionPath))
        {
            return;
        }

        var timestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmssfffffff'Z'", CultureInfo.InvariantCulture);
        var archivePath = Path.Combine(Path.GetDirectoryName(sessionPath)!, $"session.recovered.{timestamp}.json");
        var suffix = 0;
        while (File.Exists(archivePath))
        {
            suffix++;
            archivePath = Path.Combine(
                Path.GetDirectoryName(sessionPath)!,
                $"session.recovered.{timestamp}.{suffix.ToString(CultureInfo.InvariantCulture)}.json");
        }

        File.Move(sessionPath, archivePath);
    }

    private static void WriteIdleSession(string sessionPath)
    {
        var directory = Path.GetDirectoryName(sessionPath)!;
        var temporaryPath = Path.Combine(directory, $"session.{Guid.NewGuid():N}.tmp");
        var contents = JsonSerializer.SerializeToUtf8Bytes(new SessionStateRecord(RoundPhase.Idle.ToString()));
        try
        {
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 4096,
                       FileOptions.WriteThrough))
            {
                stream.Write(contents);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, sessionPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    internal sealed record SessionLockRecord(
        [property: JsonPropertyName("process_id")] int ProcessId,
        [property: JsonPropertyName("process_started_at_utc")] DateTimeOffset ProcessStartedAtUtc);

    private sealed record SessionStateRecord([property: JsonPropertyName("state")] string State);
}

public sealed class SessionLease : IDisposable
{
    private readonly string? _lockPath;
    private readonly SessionRecovery.SessionLockRecord? _lockRecord;
    private readonly ILogger<SessionRecovery> _logger;
    private FileStream? _lockStream;

    private SessionLease(
        string? lockPath,
        FileStream? lockStream,
        SessionRecovery.SessionLockRecord? lockRecord,
        ILogger<SessionRecovery> logger)
    {
        _lockPath = lockPath;
        _lockStream = lockStream;
        _lockRecord = lockRecord;
        _logger = logger;
    }

    internal static SessionLease Owned(
        string lockPath,
        FileStream lockStream,
        SessionRecovery.SessionLockRecord lockRecord,
        ILogger<SessionRecovery> logger)
    {
        return new SessionLease(lockPath, lockStream, lockRecord, logger);
    }

    internal static SessionLease Unowned(ILogger<SessionRecovery> logger)
    {
        return new SessionLease(null, null, null, logger);
    }

    public void Dispose()
    {
        var lockStream = Interlocked.Exchange(ref _lockStream, null);
        if (lockStream is null || _lockPath is null || _lockRecord is null)
        {
            return;
        }

        lockStream.Dispose();
        try
        {
            if (File.Exists(_lockPath)
                && SessionRecovery.IsSameOwner(SessionRecovery.ReadLockRecord(_lockPath), _lockRecord))
            {
                File.Delete(_lockPath);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(
                exception,
                "{event} {Code} {state}",
                "C9-IO-001",
                "C9-IO-001",
                RoundPhase.Idle.ToString());
        }
    }
}