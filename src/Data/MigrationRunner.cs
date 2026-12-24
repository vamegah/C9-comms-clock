using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace C9CommsClock.Data;

public sealed class MigrationRunner
{
    public async Task RunAsync(string dataDirectory, CancellationToken cancellationToken = default)
    {
        try
        {
            Directory.CreateDirectory(dataDirectory);
            var databasePath = Path.Combine(dataDirectory, "commsclock.db");
            await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Cache = SqliteCacheMode.Shared
            }.ToString());
            await connection.OpenAsync(cancellationToken);
            await ExecutePragmasAsync(connection, cancellationToken);

            var migrations = await ReadMigrationsAsync(cancellationToken);
            if (migrations.Count == 0)
            {
                throw new InvalidOperationException("No embedded SQL migrations are available.");
            }

            foreach (var migration in migrations.OrderBy(item => item.Version, StringComparer.Ordinal))
            {
                if (await IsMigrationAppliedAsync(connection, migration.Version, cancellationToken))
                {
                    continue;
                }

                using var transaction = connection.BeginTransaction(deferred: false);
                await using (var sqlCommand = connection.CreateCommand())
                {
                    sqlCommand.Transaction = transaction;
                    sqlCommand.CommandText = migration.Sql;
                    await sqlCommand.ExecuteNonQueryAsync(cancellationToken);
                }

                await using (var recordCommand = connection.CreateCommand())
                {
                    recordCommand.Transaction = transaction;
                    recordCommand.CommandText = "INSERT INTO schema_migrations (version, applied_at, sha256) VALUES ($version, $appliedAt, $sha256)";
                    recordCommand.Parameters.AddWithValue("$version", migration.Version);
                    recordCommand.Parameters.AddWithValue("$appliedAt", DateTimeOffset.UtcNow.ToString("O"));
                    recordCommand.Parameters.AddWithValue("$sha256", migration.Sha256);
                    await recordCommand.ExecuteNonQueryAsync(cancellationToken);
                }

                transaction.Commit();
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new FoundationException(
                "C9-STORAGE-002",
                5,
                "sqlite_migrations",
                "SQLite migration failed.",
                exception);
        }
    }

    private static async Task ExecutePragmasAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<bool> IsMigrationAppliedAsync(
        SqliteConnection connection,
        string version,
        CancellationToken cancellationToken)
    {
        await using var tableCommand = connection.CreateCommand();
        tableCommand.CommandText = "SELECT EXISTS (SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'schema_migrations')";
        var tableExists = Convert.ToInt64(await tableCommand.ExecuteScalarAsync(cancellationToken)) != 0;
        if (!tableExists)
        {
            return false;
        }

        await using var versionCommand = connection.CreateCommand();
        versionCommand.CommandText = "SELECT EXISTS (SELECT 1 FROM schema_migrations WHERE version = $version)";
        versionCommand.Parameters.AddWithValue("$version", version);
        return Convert.ToInt64(await versionCommand.ExecuteScalarAsync(cancellationToken)) != 0;
    }

    private static async Task<List<EmbeddedMigration>> ReadMigrationsAsync(CancellationToken cancellationToken)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var migrations = new List<EmbeddedMigration>();

        foreach (var resourceName in assembly.GetManifestResourceNames()
                     .Where(name => name.EndsWith(".sql", StringComparison.Ordinal))
                     .OrderBy(name => name, StringComparer.Ordinal))
        {
            await using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException("An embedded SQL migration could not be opened.");
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory, cancellationToken);
            var bytes = memory.ToArray();
            var version = Path.GetFileNameWithoutExtension(resourceName);
            migrations.Add(new EmbeddedMigration(
                version,
                Encoding.UTF8.GetString(bytes),
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()));
        }

        return migrations;
    }

    private sealed record EmbeddedMigration(string Version, string Sql, string Sha256);
}