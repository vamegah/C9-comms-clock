using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace C9CommsClock.Data;

public sealed class LeaderboardStore
{
    private const string CurrentSchemaVersion = "1.0.0";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _lockPath;
    private readonly ILogger<LeaderboardStore>? _logger;

    public LeaderboardStore(string dataDirectory, ILogger<LeaderboardStore>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        FilePath = Path.Combine(Path.GetFullPath(dataDirectory), "leaderboard.json");
        _lockPath = Path.Combine(Path.GetDirectoryName(FilePath)!, ".leaderboard.lock");
        _logger = logger;
    }

    public string FilePath { get; }

    public LeaderboardSnapshot Read()
    {
        return Execute(() =>
        {
            using var fileLock = AcquireLock();
            return ReadOrCreate();
        });
    }

    public void RecordCompletedRound(bool playerWon, bool crowdWon)
    {
        Execute(() =>
        {
            using var fileLock = AcquireLock();
            var current = ReadOrCreate();
            var updated = current with
            {
                Sessions = checked(current.Sessions + 1),
                PlayerWins = checked(current.PlayerWins + (playerWon ? 1 : 0)),
                CrowdWins = checked(current.CrowdWins + (crowdWon ? 1 : 0)),
                UpdatedAt = UtcNow()
            };
            Write(updated);
            return true;
        });
    }

    public void Reset()
    {
        Execute(() =>
        {
            using var fileLock = AcquireLock();
            _ = ReadOrCreate();
            Write(CreateEmpty());
            return true;
        });
    }

    private T Execute<T>(Func<T> operation)
    {
        try
        {
            return operation();
        }
        catch (Exception exception) when ((exception is IOException or InvalidDataException or UnauthorizedAccessException)
                                          && exception is not AtomicWriteException)
        {
            _logger?.LogError(
                "{event} {Code} {state}",
                "C9-IO-001",
                "C9-IO-001",
                $"{exception.GetType().Name} HRESULT=0x{exception.HResult:X8}");
            throw;
        }
    }

    private FileStream AcquireLock()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var timeout = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new FileStream(
                    _lockPath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    bufferSize: 1,
                    FileOptions.None);
            }
            catch (IOException exception) when (
                exception.HResult == unchecked((int)0x80070020)
                && File.Exists(_lockPath))
            {
                if (timeout.Elapsed >= TimeSpan.FromSeconds(5))
                {
                    throw new IOException("Timed out waiting for the leaderboard file lock.", exception);
                }

                Thread.Sleep(TimeSpan.FromMilliseconds(10));
            }
        }
    }

    private LeaderboardSnapshot ReadOrCreate()
    {
        if (!File.Exists(FilePath))
        {
            var initial = CreateEmpty();
            Write(initial);
            return initial;
        }

        LeaderboardSnapshot? snapshot;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(FilePath));
            if (!HasCompleteSchema(document.RootElement))
            {
                throw new InvalidDataException("The leaderboard file is missing required schema 1.0.0 fields.");
            }

            snapshot = JsonSerializer.Deserialize<LeaderboardSnapshot>(document.RootElement.GetRawText());
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The leaderboard file contains invalid JSON.", exception);
        }

        if (snapshot is null
            || snapshot.SchemaVersion != CurrentSchemaVersion
            || !snapshot.Offline
            || snapshot.Sessions < 0
            || snapshot.PlayerWins < 0
            || snapshot.CrowdWins < 0
            || !DateTimeOffset.TryParse(
                snapshot.UpdatedAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var updatedAt)
            || updatedAt.Offset != TimeSpan.Zero)
        {
            throw new InvalidDataException("The leaderboard file does not match schema 1.0.0.");
        }

        return snapshot;
    }

    private static bool HasCompleteSchema(JsonElement root)
    {
        return root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("schema_version", out var schemaVersion)
            && schemaVersion.ValueKind == JsonValueKind.String
            && root.TryGetProperty("offline", out var offline)
            && offline.ValueKind is JsonValueKind.True or JsonValueKind.False
            && root.TryGetProperty("sessions", out var sessions)
            && sessions.TryGetInt32(out _)
            && root.TryGetProperty("player_wins", out var playerWins)
            && playerWins.TryGetInt32(out _)
            && root.TryGetProperty("crowd_wins", out var crowdWins)
            && crowdWins.TryGetInt32(out _)
            && root.TryGetProperty("updated_at", out var updatedAt)
            && updatedAt.ValueKind == JsonValueKind.String;
    }

    private void Write(LeaderboardSnapshot snapshot)
    {
        try
        {
            AtomicFileWriter.Write(FilePath, stream => JsonSerializer.Serialize(stream, snapshot, JsonOptions));
        }
        catch (AtomicWriteException exception)
        {
            _logger?.LogError(
                "{event} {Code} {state}",
                AtomicWriteException.ErrorCode,
                AtomicWriteException.ErrorCode,
                $"{exception.GetType().Name} HRESULT=0x{exception.HResult:X8}");
            throw;
        }
    }

    private static LeaderboardSnapshot CreateEmpty()
    {
        return new LeaderboardSnapshot(CurrentSchemaVersion, true, 0, 0, 0, UtcNow());
    }

    private static string UtcNow()
    {
        return DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
    }
}

public sealed record LeaderboardSnapshot(
    [property: JsonPropertyName("schema_version")] string SchemaVersion,
    [property: JsonPropertyName("offline")] bool Offline,
    [property: JsonPropertyName("sessions")] int Sessions,
    [property: JsonPropertyName("player_wins")] int PlayerWins,
    [property: JsonPropertyName("crowd_wins")] int CrowdWins,
    [property: JsonPropertyName("updated_at")] string UpdatedAt);