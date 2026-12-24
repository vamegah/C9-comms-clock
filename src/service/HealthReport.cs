using System.Text.Json.Serialization;
using C9CommsClock.Configuration;
using C9CommsClock.Data;

namespace C9CommsClock.Service;

public sealed class HealthReportBuilder
{
    private static readonly string[] CheckIds =
    [
        "config", "design_params", "dataset_manifest", "dataset_checksum", "dataset_schema",
        "baselines", "sqlite_migrations", "outcome_engine"
    ];
    private readonly Dictionary<string, string> _checks = new(StringComparer.Ordinal)
    {
        ["config"] = "pass",
        ["design_params"] = "fail",
        ["dataset_manifest"] = "fail",
        ["dataset_checksum"] = "fail",
        ["dataset_schema"] = "fail",
        ["baselines"] = "fail",
        ["sqlite_migrations"] = "fail",
        ["outcome_engine"] = "pass"
    };
    private readonly List<string> _reasons = [];

    public void SetCheck(string checkId, string result)
    {
        if (!CheckIds.Contains(checkId, StringComparer.Ordinal)
            || result is not ("pass" or "fail" or "not_configured"))
        {
            throw new ArgumentOutOfRangeException(nameof(checkId));
        }

        _checks[checkId] = result;
    }

    public void AddReason(string reason)
    {
        _reasons.Add(reason);
    }

    public void Fail(FoundationException exception)
    {
        SetCheck(exception.CheckId, "fail");
        AddReason($"{exception.Code} {exception.Message}");
    }

    public void FailConfiguration(string code, string message)
    {
        SetCheck("config", "fail");
        AddReason($"{code} {message}");
    }

    public HealthDocument Build(AppOptions options, string codeVersion, DatasetLoadResult? dataset, bool configLoaded = true)
    {
        var failed = _checks.Values.Contains("fail", StringComparer.Ordinal);
        var degraded = _checks.Any(pair => pair.Key != "outcome_engine" && pair.Value == "not_configured");
        var status = failed ? "unready" : degraded ? "degraded" : "ready";
        var checks = CheckIds.Select(checkId => new HealthCheck(checkId, _checks[checkId])).ToArray();
        return new HealthDocument(
            status,
            DateTimeOffset.UtcNow.ToString("O"),
            codeVersion,
            new ConfigHealth(configLoaded, "appsettings.json", "file"),
            new ModelHealth(
                dataset?.ModelConfigured == true ? dataset.ModelSha256 : null,
                dataset?.FormulaVersion ?? "1.0.0",
                "data/calls.json"),
            new DatasetHealth(dataset?.DatasetId, dataset?.StatesSha256, dataset?.Synthetic),
            checks,
            _reasons.ToArray());
    }
}

public sealed record HealthDocument(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("generated_at")] string GeneratedAt,
    [property: JsonPropertyName("code_version")] string CodeVersion,
    [property: JsonPropertyName("config")] ConfigHealth Config,
    [property: JsonPropertyName("model")] ModelHealth Model,
    [property: JsonPropertyName("dataset")] DatasetHealth Dataset,
    [property: JsonPropertyName("checks")] IReadOnlyList<HealthCheck> Checks,
    [property: JsonPropertyName("reasons")] IReadOnlyList<string> Reasons);

public sealed record ConfigHealth(
    [property: JsonPropertyName("loaded")] bool Loaded,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("layer")] string Layer);

public sealed record ModelHealth(
    [property: JsonPropertyName("identity")] string? Identity,
    [property: JsonPropertyName("formula_version")] string FormulaVersion,
    [property: JsonPropertyName("path")] string Path);

public sealed record DatasetHealth(
    [property: JsonPropertyName("dataset_id")] string? DatasetId,
    [property: JsonPropertyName("sha256")] string? Sha256,
    [property: JsonPropertyName("synthetic")] bool? Synthetic);

public sealed record HealthCheck(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("result")] string Result);