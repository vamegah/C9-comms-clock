using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class FoundationReadinessTests
{
    [Fact]
    public async Task HealthRejectsCorruptFixtureChecksum()
    {
        using var app = AppProcess.Create();
        var statesPath = StatesPath(app);
        File.AppendAllText(statesPath, " ");

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 5, nameof(HealthRejectsCorruptFixtureChecksum));
        Assert.Contains("C9-DATA-001", result.StandardError);
        using var health = ReadHealth(app);
        Assert.Equal("unready", health.RootElement.GetProperty("status").GetString());
        Assert.Equal("fail", GetCheck(health, "dataset_checksum"));
    }

    [Fact]
    public async Task HealthDegradesWhenModelFileIsAbsent()
    {
        using var app = AppProcess.Create();
        File.Delete(Path.Combine(app.OutputDirectory, "data", "calls.json"));

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 0, nameof(HealthDegradesWhenModelFileIsAbsent));
        using var health = ReadHealth(app);
        Assert.Equal("degraded", health.RootElement.GetProperty("status").GetString());
        Assert.Equal("not_configured", GetCheck(health, "design_params"));
        Assert.Equal("pass", GetCheck(health, "outcome_engine"));
        Assert.Equal("pass", GetCheck(health, "dataset_schema"));
    }

    [Fact]
    public async Task HealthDegradesWhenParametersFileIsAbsent()
    {
        using var app = AppProcess.Create();
        File.Delete(Path.Combine(app.OutputDirectory, "data", "parameters.json"));

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 0, nameof(HealthDegradesWhenParametersFileIsAbsent));
        using var health = ReadHealth(app);
        Assert.Equal("degraded", health.RootElement.GetProperty("status").GetString());
        Assert.Equal("not_configured", GetCheck(health, "design_params"));
    }

    [Fact]
    public async Task HealthRejectsInvalidDesignMetadata()
    {
        using var app = AppProcess.Create();
        var callsPath = Path.Combine(app.OutputDirectory, "data", "calls.json");
        var calls = JsonNode.Parse(File.ReadAllText(callsPath))!.AsArray();
        calls[0]!["rationale"] = "";
        File.WriteAllText(callsPath, calls.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        UpdateManifestChecksum(app, "../calls.json", callsPath);

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 1, nameof(HealthRejectsInvalidDesignMetadata));
        Assert.Contains("C9-MODEL-002", result.StandardError);
        using var health = ReadHealth(app);
        Assert.Equal("unready", health.RootElement.GetProperty("status").GetString());
        Assert.Equal("fail", GetCheck(health, "design_params"));
    }

    [Fact]
    public async Task HealthRejectsMissingParameterRationale()
    {
        using var app = AppProcess.Create();
        var parametersPath = Path.Combine(app.OutputDirectory, "data", "parameters.json");
        var parameters = JsonNode.Parse(File.ReadAllText(parametersPath))!.AsObject();
        parameters["rationale"] = " ";
        File.WriteAllText(parametersPath, parameters.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        UpdateManifestChecksum(app, "../parameters.json", parametersPath);

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 1, nameof(HealthRejectsMissingParameterRationale));
        Assert.Contains("C9-MODEL-002", result.StandardError);
        using var health = ReadHealth(app);
        Assert.Equal("fail", GetCheck(health, "design_params"));
    }

    [Fact]
    public async Task HealthReportsMissingBaselineWithDedicatedCode()
    {
        using var app = AppProcess.Create();
        var statesPath = StatesPath(app);
        var states = JsonNode.Parse(File.ReadAllText(statesPath))!.AsObject();
        states["states"]!.AsArray()[0]!.AsObject().Remove("baseline");
        File.WriteAllText(statesPath, states.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        UpdateManifestChecksum(app, "states.json", statesPath);

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 1, nameof(HealthReportsMissingBaselineWithDedicatedCode));
        Assert.Contains("C9-DATA-004", result.StandardError);
        using var health = ReadHealth(app);
        Assert.Equal("fail", GetCheck(health, "baselines"));
    }

    [Fact]
    public async Task HealthRejectsSchemaMismatchAfterChecksumVerification()
    {
        using var app = AppProcess.Create();
        var statesPath = StatesPath(app);
        var states = JsonNode.Parse(File.ReadAllText(statesPath))!.AsObject();
        states["schema_version"] = "9.9.9";
        File.WriteAllText(statesPath, states.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        UpdateManifestChecksum(app, "states.json", statesPath);

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 5, nameof(HealthRejectsSchemaMismatchAfterChecksumVerification));
        Assert.Contains("C9-DATA-002", result.StandardError);
        using var health = ReadHealth(app);
        Assert.Equal("fail", GetCheck(health, "dataset_schema"));
    }

    [Fact]
    public async Task HealthRejectsSchemaFieldsWithIncorrectTypes()
    {
        using var app = AppProcess.Create();
        var statesPath = StatesPath(app);
        var states = JsonNode.Parse(File.ReadAllText(statesPath))!.AsObject();
        states["states"]!.AsArray()[0]!["synthetic"] = "true";
        File.WriteAllText(statesPath, states.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        UpdateManifestChecksum(app, "states.json", statesPath);

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 5, nameof(HealthRejectsSchemaFieldsWithIncorrectTypes));
        Assert.Contains("C9-DATA-002", result.StandardError);
        using var health = ReadHealth(app);
        Assert.Equal("fail", GetCheck(health, "dataset_schema"));
    }

    [Fact]
    public async Task HealthReportsMissingManifestWithDedicatedCode()
    {
        using var app = AppProcess.Create();
        File.Delete(ManifestPath(app));

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 5, nameof(HealthReportsMissingManifestWithDedicatedCode));
        Assert.Contains("C9-DATA-003", result.StandardError);
        using var health = ReadHealth(app);
        Assert.Equal("fail", GetCheck(health, "dataset_manifest"));
    }

    [Fact]
    public async Task HealthAppliesMigrationsIdempotentlyAndAppendsDatasetAudit()
    {
        using var app = AppProcess.Create();
        var firstRun = await app.RunAsync(["--health"]);
        AppProcess.AssertExitCode(firstRun, 0, "First idempotent migration health run");
        var secondRun = await app.RunAsync(["--health"]);
        AppProcess.AssertExitCode(secondRun, 0, "Second idempotent migration health run");

        var databasePath = Path.Combine(app.OutputDirectory, "data", "commsclock.db");
        await using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync();

        await using (var migrations = connection.CreateCommand())
        {
            migrations.CommandText = "SELECT COUNT(*) FROM schema_migrations";
            Assert.Equal(1L, (long)(await migrations.ExecuteScalarAsync())!);
        }

        await using var audit = connection.CreateCommand();
        audit.CommandText = "SELECT id, ts, actor, action, target, dataset_id, model_sha256, outcome, prev_hash, hash FROM audit_log ORDER BY id";
        await using var reader = await audit.ExecuteReaderAsync();
        var previousHash = new string('0', 64);
        var rows = 0;
        while (await reader.ReadAsync())
        {
            var id = reader.GetInt64(0);
            var timestamp = reader.GetString(1);
            var actor = reader.GetString(2);
            var action = reader.GetString(3);
            var target = reader.IsDBNull(4) ? null : reader.GetString(4);
            var datasetId = reader.IsDBNull(5) ? null : reader.GetString(5);
            var modelSha256 = reader.IsDBNull(6) ? null : reader.GetString(6);
            var outcome = reader.IsDBNull(7) ? null : reader.GetString(7);
            var storedPreviousHash = reader.GetString(8);
            var storedHash = reader.GetString(9);
            var payload = JsonSerializer.Serialize(new AuditHashPayload(
                id,
                timestamp,
                actor,
                action,
                target,
                datasetId,
                modelSha256,
                outcome,
                storedPreviousHash));
            var expectedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

            Assert.Equal(previousHash, storedPreviousHash);
            Assert.Equal(expectedHash, storedHash);
            Assert.Equal("dataset_load", action);
            Assert.Equal("c9-synthetic-2026", datasetId);
            Assert.False(string.IsNullOrWhiteSpace(modelSha256));
            previousHash = storedHash;
            rows++;
        }

        Assert.Equal(2, rows);
    }

    [Fact]
    public async Task SmokeRunsOfflineWithoutFixtureFiles()
    {
        using var app = AppProcess.Create();
        Directory.Delete(Path.Combine(app.OutputDirectory, "data", "fixtures"), recursive: true);

        var result = await app.RunAsync(["--offline", "--smoke"]);

        AppProcess.AssertExitCode(result, 0, nameof(SmokeRunsOfflineWithoutFixtureFiles));
        Assert.Contains("SMOKE_COMPLETE", result.StandardOutput, StringComparison.Ordinal);
    }

    private static JsonDocument ReadHealth(AppProcess app)
    {
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(app.OutputDirectory, "data", "health.json")));
    }

    private static string GetCheck(JsonDocument health, string checkId)
    {
        return health.RootElement.GetProperty("checks").EnumerateArray()
            .Single(check => check.GetProperty("id").GetString() == checkId)
            .GetProperty("result").GetString()!;
    }

    private static string StatesPath(AppProcess app)
    {
        return Path.Combine(app.OutputDirectory, "data", "fixtures", "states.json");
    }

    private static string ManifestPath(AppProcess app)
    {
        return Path.Combine(app.OutputDirectory, "data", "fixtures", "manifest.json");
    }

    private static void UpdateManifestChecksum(AppProcess app, string filePath, string contentPath)
    {
        var manifest = JsonNode.Parse(File.ReadAllText(ManifestPath(app)))!.AsObject();
        var file = manifest["files"]!.AsArray()
            .Select(node => node!.AsObject())
            .Single(entry => entry["path"]!.GetValue<string>() == filePath);
        file["sha256"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(contentPath))).ToLowerInvariant();
        File.WriteAllText(ManifestPath(app), manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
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