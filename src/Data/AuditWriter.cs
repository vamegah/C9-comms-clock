using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace C9CommsClock.Data;

public sealed class AuditWriter
{
    private const string InitialHash = "0000000000000000000000000000000000000000000000000000000000000000";

    public async Task AppendDatasetLoadAsync(
        string dataDirectory,
        string datasetId,
        string modelSha256,
        CancellationToken cancellationToken = default)
    {
        var databasePath = Path.Combine(dataDirectory, "commsclock.db");
        try
        {
            await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWrite,
                Cache = SqliteCacheMode.Shared
            }.ToString());
            await connection.OpenAsync(cancellationToken);
            await ExecutePragmasAsync(connection, cancellationToken);
            using var transaction = connection.BeginTransaction(deferred: false);

            var id = await ReadNextIdAsync(connection, transaction, cancellationToken);
            var previousHash = await ReadPreviousHashAsync(connection, transaction, cancellationToken);
            var timestamp = DateTimeOffset.UtcNow.ToString("O");
            var payload = new AuditHashPayload(
                id,
                timestamp,
                "system",
                "dataset_load",
                "data/fixtures/manifest.json",
                datasetId,
                modelSha256,
                "loaded",
                previousHash);
            var canonicalBytes = JsonSerializer.SerializeToUtf8Bytes(payload);
            var hash = Convert.ToHexString(SHA256.HashData(canonicalBytes)).ToLowerInvariant();

            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO audit_log (id, ts, actor, action, target, dataset_id, model_sha256, outcome, prev_hash, hash) VALUES ($id, $ts, $actor, $action, $target, $datasetId, $modelSha256, $outcome, $previousHash, $hash)";
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$ts", timestamp);
            command.Parameters.AddWithValue("$actor", payload.Actor);
            command.Parameters.AddWithValue("$action", payload.Action);
            command.Parameters.AddWithValue("$target", payload.Target);
            command.Parameters.AddWithValue("$datasetId", payload.DatasetId);
            command.Parameters.AddWithValue("$modelSha256", payload.ModelSha256);
            command.Parameters.AddWithValue("$outcome", payload.Outcome);
            command.Parameters.AddWithValue("$previousHash", previousHash);
            command.Parameters.AddWithValue("$hash", hash);
            await command.ExecuteNonQueryAsync(cancellationToken);
            transaction.Commit();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new FoundationException(
                "C9-IO-001",
                3,
                "sqlite_migrations",
                "Dataset load audit could not be recorded.",
                exception);
        }
    }

    private static async Task ExecutePragmasAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<long> ReadNextIdAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COALESCE(MAX(id), 0) + 1 FROM audit_log";
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken));
    }

    private static async Task<string> ReadPreviousHashAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT hash FROM audit_log ORDER BY id DESC LIMIT 1";
        return await command.ExecuteScalarAsync(cancellationToken) as string ?? InitialHash;
    }

    private sealed record AuditHashPayload(
        [property: JsonPropertyName("id")] long Id,
        [property: JsonPropertyName("ts")] string Timestamp,
        [property: JsonPropertyName("actor")] string Actor,
        [property: JsonPropertyName("action")] string Action,
        [property: JsonPropertyName("target")] string? Target,
        [property: JsonPropertyName("dataset_id")] string? DatasetId,
        [property: JsonPropertyName("model_sha256")] string? ModelSha256,
        [property: JsonPropertyName("outcome")] string? Outcome,
        [property: JsonPropertyName("prev_hash")] string PreviousHash);
}