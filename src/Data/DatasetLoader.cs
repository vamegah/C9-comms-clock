using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using C9CommsClock.Core;

namespace C9CommsClock.Data;

public sealed class DatasetLoader
{
    private const string DatasetId = "c9-synthetic-2026";
    private const string SchemaVersion = "1.0.0";
    private const string FormulaVersion = "1.0.0";
    private static readonly string[] CallIds =
    [
        "CALL_BAIT_AND_COLLAPSE",
        "CALL_FORCE_OBJECTIVE",
        "CALL_RESET_SCALE",
        "CALL_TRADE_SIDE"
    ];
    private static readonly string[] StateFields =
    [
        "id", "minute", "gold_diff", "objective_score_us", "objective_score_them", "map_zone",
        "alive_us", "alive_them", "call_options", "baseline", "scores", "synthetic"
    ];
    private static readonly string[] HeaderFields =
    [
        "dataset_id", "schema_version", "generator_version", "generator_sha256", "seed", "synthetic",
        "source", "n", "created_at", "model_sha256", "formula_version", "states"
    ];
    private static readonly string[] MapZones = ["River", "TopLane", "BotLane", "MidLane", "BaseUs", "BaseThem"];

    public DatasetLoadResult Load(string dataDirectory, Action<string, string> setCheck)
    {
        var fixtureDirectory = Path.Combine(dataDirectory, "fixtures");
        var manifestPath = Path.Combine(fixtureDirectory, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            throw DataFailure("C9-DATA-003", 5, "dataset_manifest", "Dataset manifest is missing.");
        }

        using var manifestDocument = ParseFile(manifestPath, "dataset_manifest", "C9-DATA-002", 5);
        ManifestData manifest;
        try
        {
            manifest = ValidateManifest(manifestDocument.RootElement);
        }
        catch (FoundationException)
        {
            throw;
        }
        catch (Exception exception) when (IsSchemaValueException(exception))
        {
            throw DataFailure("C9-DATA-002", 5, "dataset_manifest", "Dataset manifest metadata is invalid.", exception);
        }

        setCheck("dataset_manifest", "pass");

        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["states.json"] = Path.Combine(fixtureDirectory, "states.json"),
            ["../calls.json"] = Path.Combine(dataDirectory, "calls.json"),
            ["../parameters.json"] = Path.Combine(dataDirectory, "parameters.json")
        };
        var presentFiles = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var designFilesMissing = false;

        foreach (var manifestFile in manifest.Files)
        {
            var filePath = files[manifestFile.Path];
            if (!File.Exists(filePath))
            {
                if (manifestFile.Path == "states.json")
                {
                    throw DataFailure("C9-DATA-003", 5, "dataset_manifest", "Required state fixture is missing.");
                }

                designFilesMissing = true;
                continue;
            }

            var bytes = ReadFile(filePath, "dataset_checksum");
            var actualSha256 = Hash(bytes);
            if (!string.Equals(actualSha256, manifestFile.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw DataFailure("C9-DATA-001", 5, "dataset_checksum", $"Checksum mismatch for '{manifestFile.Path}'.");
            }

            presentFiles.Add(manifestFile.Path, bytes);
        }

        setCheck("dataset_checksum", "pass");
        using var statesDocument = ParseBytes(presentFiles["states.json"], "dataset_schema", "C9-DATA-002", 5);
        var statesRoot = statesDocument.RootElement;
        var stateRows = statesRoot.GetProperty("states");
        try
        {
            ValidateStatesHeader(statesRoot);
            ValidateBaselinesPresent(stateRows);
            ValidateStates(stateRows);
        }
        catch (FoundationException)
        {
            throw;
        }
        catch (Exception exception) when (IsSchemaValueException(exception))
        {
            throw DataFailure("C9-DATA-002", 5, "dataset_schema", "State fixture does not match schema 1.0.0.", exception);
        }

        setCheck("dataset_schema", "pass");
        setCheck("baselines", "pass");

        var fixtureStates = ReadFixtureStates(stateRows);
        var rowCount = statesRoot.GetProperty("n").GetInt32();
        var modelSha256 = statesRoot.GetProperty("model_sha256").GetString()!;
        var formulaVersion = statesRoot.GetProperty("formula_version").GetString()!;
        if (designFilesMissing)
        {
            setCheck("design_params", "not_configured");
            return new DatasetLoadResult(
                DatasetId,
                manifest.StatesSha256,
                modelSha256,
                formulaVersion,
                true,
                false,
                fixtureStates,
                rowCount);
        }

        string actualModelSha256;
        OutcomeParameters outcomeParameters;
        try
        {
            using var callsDocument = ParseBytes(presentFiles["../calls.json"], "design_params", "C9-MODEL-002", 1);
            using var parametersDocument = ParseBytes(presentFiles["../parameters.json"], "design_params", "C9-MODEL-002", 1);
            ValidateDesignFiles(callsDocument.RootElement, parametersDocument.RootElement);
            actualModelSha256 = CalculateModelSha256(callsDocument.RootElement, parametersDocument.RootElement);
            outcomeParameters = CreateOutcomeParameters(callsDocument.RootElement, parametersDocument.RootElement);
        }
        catch (FoundationException)
        {
            throw;
        }
        catch (Exception exception) when (IsSchemaValueException(exception))
        {
            throw DataFailure("C9-MODEL-002", 1, "design_params", "Design model contract is invalid.", exception);
        }
        if (!string.Equals(actualModelSha256, modelSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw DataFailure("C9-MODEL-002", 1, "design_params", "Design model hash does not match the state fixture.");
        }

        setCheck("design_params", "pass");
        return new DatasetLoadResult(
            DatasetId,
            manifest.StatesSha256,
            modelSha256,
            formulaVersion,
            true,
            true,
            fixtureStates,
            rowCount,
            outcomeParameters);
    }

    private static ManifestData ValidateManifest(JsonElement root)
    {
        RequireProperties(root, ["files", "dataset_id", "generator_sha256", "seed", "synthetic", "created_at"], "C9-DATA-002", 5, "dataset_manifest");
        if (root.GetProperty("dataset_id").GetString() != DatasetId
            || !root.GetProperty("synthetic").GetBoolean()
            || root.GetProperty("seed").GetInt32() != 20260101
            || !IsSha256(root.GetProperty("generator_sha256").GetString())
            || !IsUtcTimestamp(root.GetProperty("created_at").GetString()))
        {
            throw DataFailure("C9-DATA-002", 5, "dataset_manifest", "Dataset manifest metadata is invalid.");
        }

        var entries = root.GetProperty("files");
        if (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() != 3)
        {
            throw DataFailure("C9-DATA-002", 5, "dataset_manifest", "Dataset manifest file list is invalid.");
        }

        var manifestFiles = new List<ManifestFile>();
        foreach (var entry in entries.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("path", out var pathElement))
            {
                throw DataFailure("C9-DATA-002", 5, "dataset_manifest", "Dataset manifest file entry is invalid.");
            }

            var path = pathElement.GetString();
            var expectedProperties = path switch
            {
                "states.json" => new[] { "path", "sha256", "row_count", "schema_version" },
                "../calls.json" or "../parameters.json" => new[] { "path", "sha256", "row_count" },
                _ => null
            };
            if (expectedProperties is null)
            {
                throw DataFailure("C9-DATA-002", 5, "dataset_manifest", "Dataset manifest contains an unsupported file path.");
            }

            RequireProperties(entry, expectedProperties, "C9-DATA-002", 5, "dataset_manifest");
            var expectedRowCount = path switch
            {
                "states.json" => 120,
                "../calls.json" => 4,
                _ => 1
            };
            if (!IsSha256(entry.GetProperty("sha256").GetString())
                || entry.GetProperty("row_count").GetInt32() != expectedRowCount
                || (path == "states.json" && entry.GetProperty("schema_version").GetString() != SchemaVersion))
            {
                throw DataFailure("C9-DATA-002", 5, "dataset_manifest", "Dataset manifest file metadata is invalid.");
            }

            manifestFiles.Add(new ManifestFile(path!, entry.GetProperty("sha256").GetString()!));
        }

        if (manifestFiles.Select(file => file.Path).Distinct(StringComparer.Ordinal).Count() != 3
            || !manifestFiles.Any(file => file.Path == "states.json")
            || !manifestFiles.Any(file => file.Path == "../calls.json")
            || !manifestFiles.Any(file => file.Path == "../parameters.json"))
        {
            throw DataFailure("C9-DATA-002", 5, "dataset_manifest", "Dataset manifest must list each required file exactly once.");
        }

        var stateFile = manifestFiles.Single(file => file.Path == "states.json");
        return new ManifestData(manifestFiles, stateFile.Sha256);
    }

    private static void ValidateStatesHeader(JsonElement root)
    {
        RequireProperties(root, HeaderFields, "C9-DATA-002", 5, "dataset_schema");
        if (root.GetProperty("dataset_id").GetString() != DatasetId
            || root.GetProperty("schema_version").GetString() != SchemaVersion
            || root.GetProperty("generator_version").GetString() != "1.0.0"
            || !IsSha256(root.GetProperty("generator_sha256").GetString())
            || root.GetProperty("seed").GetInt32() != 20260101
            || !root.GetProperty("synthetic").GetBoolean()
            || root.GetProperty("source").GetString() != "generated"
            || root.GetProperty("n").GetInt32() != 120
            || !IsUtcTimestamp(root.GetProperty("created_at").GetString())
            || !IsSha256(root.GetProperty("model_sha256").GetString())
            || root.GetProperty("formula_version").GetString() != FormulaVersion
            || root.GetProperty("states").ValueKind != JsonValueKind.Array
            || root.GetProperty("states").GetArrayLength() != 120)
        {
            throw DataFailure("C9-DATA-002", 5, "dataset_schema", "State fixture header does not match schema 1.0.0.");
        }

    }

    private static void ValidateBaselinesPresent(JsonElement states)
    {
        foreach (var state in states.EnumerateArray())
        {
            if (state.ValueKind != JsonValueKind.Object
                || !state.TryGetProperty("baseline", out var baseline)
                || baseline.ValueKind == JsonValueKind.Null)
            {
                throw DataFailure("C9-DATA-004", 1, "baselines", "A state baseline is missing.");
            }
        }
    }

    private static void ValidateStates(JsonElement states)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var state in states.EnumerateArray())
        {
            RequireProperties(state, StateFields, "C9-DATA-002", 5, "dataset_schema");
            var id = state.GetProperty("id").GetString();
            if (!IsStateId(id) || !ids.Add(id!))
            {
                throw DataFailure("C9-DATA-002", 5, "dataset_schema", "State identifiers must be unique S-#### values.");
            }

            if (!IsIntegerInRange(state.GetProperty("minute"), 0, 45)
                || !IsInteger(state.GetProperty("gold_diff"))
                || !IsIntegerInRange(state.GetProperty("objective_score_us"), 0, 3)
                || !IsIntegerInRange(state.GetProperty("objective_score_them"), 0, 3)
                || !IsIntegerInRange(state.GetProperty("alive_us"), 1, 5)
                || !IsIntegerInRange(state.GetProperty("alive_them"), 1, 5)
                || !MapZones.Contains(state.GetProperty("map_zone").GetString(), StringComparer.Ordinal)
                || !state.GetProperty("synthetic").GetBoolean())
            {
                throw DataFailure("C9-DATA-002", 5, "dataset_schema", "A state record contains an invalid field value.");
            }

            var options = state.GetProperty("call_options");
            var optionIds = options.ValueKind == JsonValueKind.Array
                ? options.EnumerateArray().Select(value => value.GetString()).ToArray()
                : [];
            if (optionIds.Length != 4
                || !optionIds.SequenceEqual(CallIds, StringComparer.Ordinal))
            {
                throw DataFailure("C9-DATA-002", 5, "dataset_schema", "Each state must list four call ids in ordinal order.");
            }

            var baseline = state.GetProperty("baseline");
            RequireProperties(baseline, ["value", "median_call"], "C9-DATA-002", 5, "dataset_schema");
            if (!IsFiniteNumber(baseline.GetProperty("value"))
                || !CallIds.Contains(baseline.GetProperty("median_call").GetString(), StringComparer.Ordinal))
            {
                throw DataFailure("C9-DATA-002", 5, "dataset_schema", "A state baseline is invalid.");
            }

            var scores = state.GetProperty("scores");
            RequireProperties(scores, CallIds, "C9-DATA-002", 5, "dataset_schema");
            foreach (var score in scores.EnumerateObject())
            {
                if (!IsFiniteNumber(score.Value))
                {
                    throw DataFailure("C9-DATA-002", 5, "dataset_schema", "A state score is invalid.");
                }
            }
        }
    }

    private static IReadOnlyList<FixtureState> ReadFixtureStates(JsonElement states)
    {
        return states.EnumerateArray().Select(state =>
        {
            var baseline = state.GetProperty("baseline");
            var scores = state.GetProperty("scores")
                .EnumerateObject()
                .ToDictionary(property => property.Name, property => property.Value.GetDouble(), StringComparer.Ordinal);
            return new FixtureState(
                state.GetProperty("id").GetString()!,
                state.GetProperty("minute").GetInt32(),
                state.GetProperty("gold_diff").GetInt32(),
                state.GetProperty("objective_score_us").GetInt32(),
                state.GetProperty("objective_score_them").GetInt32(),
                state.GetProperty("map_zone").GetString()!,
                state.GetProperty("alive_us").GetInt32(),
                state.GetProperty("alive_them").GetInt32(),
                state.GetProperty("call_options").EnumerateArray().Select(option => option.GetString()!).ToArray(),
                new FixtureBaseline(
                    baseline.GetProperty("value").GetDouble(),
                    baseline.GetProperty("median_call").GetString()!),
                scores,
                state.GetProperty("synthetic").GetBoolean());
        }).ToArray();
    }

    private static void ValidateDesignFiles(JsonElement calls, JsonElement parameters)
    {
        if (calls.ValueKind != JsonValueKind.Array || calls.GetArrayLength() != CallIds.Length)
        {
            throw DataFailure("C9-MODEL-002", 1, "design_params", "The design model must contain the four approved calls.");
        }

        var seenCallIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var call in calls.EnumerateArray())
        {
            RequireProperties(call, ["id", "gold_swing", "objective_swing", "risk", "source", "rationale", "synthetic"], "C9-MODEL-002", 1, "design_params");
            var id = call.GetProperty("id").GetString();
            if (!CallIds.Contains(id, StringComparer.Ordinal)
                || !seenCallIds.Add(id!)
                || call.GetProperty("source").GetString() != "design"
                || string.IsNullOrWhiteSpace(call.GetProperty("rationale").GetString())
                || !call.GetProperty("synthetic").GetBoolean()
                || !IsFiniteNumber(call.GetProperty("gold_swing"))
                || !IsFiniteNumber(call.GetProperty("objective_swing"))
                || !IsFiniteNumber(call.GetProperty("risk")))
            {
                throw DataFailure("C9-MODEL-002", 1, "design_params", "A call entry violates the approved design contract.");
            }
        }

        RequireProperties(parameters,
            ["formula_version", "clamp", "weights", "risk_escalation", "gold_escalation_alive", "gold_escalation_minute", "source", "rationale", "synthetic"],
            "C9-MODEL-002", 1, "design_params");
        if (parameters.GetProperty("formula_version").GetString() != FormulaVersion
            || parameters.GetProperty("source").GetString() != "design"
            || string.IsNullOrWhiteSpace(parameters.GetProperty("rationale").GetString())
            || !parameters.GetProperty("synthetic").GetBoolean())
        {
            throw DataFailure("C9-MODEL-002", 1, "design_params", "Parameter metadata violates the approved design contract.");
        }

        var clamp = parameters.GetProperty("clamp");
        RequireProperties(clamp, ["gold_denominator", "objective_denominator", "alive_denominator", "minute_base", "minute_span"], "C9-MODEL-002", 1, "design_params");
        var weights = parameters.GetProperty("weights");
        RequireProperties(weights, ["gold", "objective", "risk"], "C9-MODEL-002", 1, "design_params");
        foreach (var property in clamp.EnumerateObject().Concat(weights.EnumerateObject()))
        {
            if (!IsFiniteNumber(property.Value) || property.Value.GetDouble() <= 0)
            {
                throw DataFailure("C9-MODEL-002", 1, "design_params", "A design parameter is invalid.");
            }
        }

        foreach (var name in new[] { "risk_escalation", "gold_escalation_alive", "gold_escalation_minute" })
        {
            if (!IsFiniteNumber(parameters.GetProperty(name)) || parameters.GetProperty(name).GetDouble() < 0)
            {
                throw DataFailure("C9-MODEL-002", 1, "design_params", "A design escalation parameter is invalid.");
            }
        }
    }

    private static string CalculateModelSha256(JsonElement calls, JsonElement parameters)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("calls");
            writer.WriteStartArray();
            foreach (var call in calls.EnumerateArray().OrderBy(value => value.GetProperty("id").GetString(), StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                foreach (var name in new[] { "id", "gold_swing", "objective_swing", "risk", "source", "rationale", "synthetic" })
                {
                    writer.WritePropertyName(name);
                    call.GetProperty(name).WriteTo(writer);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WritePropertyName("parameters");
            WriteSortedJson(parameters, writer);
            writer.WriteString("formula_version", FormulaVersion);
            writer.WriteEndObject();
        }

        return Hash(stream.ToArray());
    }

    private static OutcomeParameters CreateOutcomeParameters(JsonElement calls, JsonElement parameters)
    {
        var callParameters = calls.EnumerateArray().ToDictionary(
            call => call.GetProperty("id").GetString()!,
            call => new CallParameters(
                call.GetProperty("gold_swing").GetDouble(),
                call.GetProperty("objective_swing").GetDouble(),
                call.GetProperty("risk").GetDouble()),
            StringComparer.Ordinal);
        var clamp = parameters.GetProperty("clamp");
        var weights = parameters.GetProperty("weights");

        return new OutcomeParameters(
            callParameters,
            new OutcomeClampParameters(
                clamp.GetProperty("gold_denominator").GetDouble(),
                clamp.GetProperty("objective_denominator").GetDouble(),
                clamp.GetProperty("alive_denominator").GetDouble(),
                clamp.GetProperty("minute_base").GetDouble(),
                clamp.GetProperty("minute_span").GetDouble()),
            new OutcomeWeights(
                weights.GetProperty("gold").GetDouble(),
                weights.GetProperty("objective").GetDouble(),
                weights.GetProperty("risk").GetDouble()),
            parameters.GetProperty("risk_escalation").GetDouble(),
            parameters.GetProperty("gold_escalation_alive").GetDouble(),
            parameters.GetProperty("gold_escalation_minute").GetDouble());
    }

    private static void WriteSortedJson(JsonElement value, Utf8JsonWriter writer)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteSortedJson(property.Value, writer);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                {
                    WriteSortedJson(item, writer);
                }

                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private static void RequireProperties(
        JsonElement element,
        IEnumerable<string> expectedNames,
        string code,
        int exitCode,
        string checkId)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw DataFailure(code, exitCode, checkId, "A JSON object has the wrong type.");
        }

        var expected = expectedNames.ToHashSet(StringComparer.Ordinal);
        var actual = element.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        if (!expected.SetEquals(actual))
        {
            throw DataFailure(code, exitCode, checkId, "A JSON object does not match its required schema.");
        }
    }

    private static JsonDocument ParseFile(string path, string checkId, string code, int exitCode)
    {
        return ParseBytes(ReadFile(path, checkId), checkId, code, exitCode);
    }

    private static JsonDocument ParseBytes(byte[] bytes, string checkId, string code, int exitCode)
    {
        try
        {
            return JsonDocument.Parse(bytes);
        }
        catch (JsonException exception)
        {
            throw DataFailure(code, exitCode, checkId, "A JSON file is malformed.", exception);
        }
    }

    private static byte[] ReadFile(string path, string checkId)
    {
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw DataFailure("C9-IO-001", 3, checkId, "A required data file could not be read.", exception);
        }
    }

    private static bool IsInteger(JsonElement element)
    {
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out _);
    }

    private static bool IsIntegerInRange(JsonElement element, int minimum, int maximum)
    {
        return IsInteger(element) && element.GetInt32() >= minimum && element.GetInt32() <= maximum;
    }

    private static bool IsFiniteNumber(JsonElement element)
    {
        return element.ValueKind == JsonValueKind.Number
            && element.TryGetDouble(out var value)
            && double.IsFinite(value);
    }

    private static bool IsStateId(string? value)
    {
        return value is { Length: 6 }
            && value.StartsWith("S-", StringComparison.Ordinal)
            && value.AsSpan(2).ToString().All(char.IsAsciiDigit);
    }

    private static bool IsSha256(string? value)
    {
        return value is { Length: 64 } && value.All(Uri.IsHexDigit);
    }

    private static bool IsUtcTimestamp(string? value)
    {
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var timestamp)
            && timestamp.Offset == TimeSpan.Zero;
    }

    private static string Hash(byte[] bytes)
    {
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    private static bool IsSchemaValueException(Exception exception)
    {
        return exception is InvalidOperationException or FormatException or OverflowException or ArgumentException;
    }

    private static FoundationException DataFailure(
        string code,
        int exitCode,
        string checkId,
        string message,
        Exception? innerException = null)
    {
        return new FoundationException(code, exitCode, checkId, message, innerException);
    }

    private sealed record ManifestFile(string Path, string Sha256);

    private sealed record ManifestData(IReadOnlyList<ManifestFile> Files, string StatesSha256);
}

public sealed record DatasetLoadResult(
    string DatasetId,
    string StatesSha256,
    string ModelSha256,
    string FormulaVersion,
    bool Synthetic,
    bool ModelConfigured,
    IReadOnlyList<FixtureState> States,
    int RowCount,
    OutcomeParameters? OutcomeParameters = null);