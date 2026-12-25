using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using C9CommsClock.Core;
using C9CommsClock.Data;

namespace C9CommsClock.Service;

public sealed record CrowdStateSnapshot(
    [property: JsonPropertyName("phase")] RoundPhase Phase,
    [property: JsonPropertyName("fixture")] FixtureState Fixture,
    [property: JsonPropertyName("dataset_id")] string DatasetId,
    [property: JsonPropertyName("n")] int RowCount,
    [property: JsonPropertyName("synthetic")] bool Synthetic);

public sealed record VoteTally(
    [property: JsonPropertyName("call_id")] string CallId,
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("percentage")] string Percentage);

public sealed record IpcEnvelope(
    [property: JsonPropertyName("protocol_version")] int ProtocolVersion,
    [property: JsonPropertyName("state")] CrowdStateSnapshot? State,
    [property: JsonPropertyName("votes")] IReadOnlyList<string>? Votes,
    [property: JsonPropertyName("tally")] IReadOnlyList<VoteTally>? Tally,
    [property: JsonPropertyName("session_id")] string SessionId)
{
    public const int CurrentProtocolVersion = 1;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize(IpcEnvelope envelope)
    {
        return JsonSerializer.Serialize(envelope, SerializerOptions);
    }

    public static IpcEnvelope? Deserialize(string json)
    {
        return JsonSerializer.Deserialize<IpcEnvelope>(json, SerializerOptions);
    }

    public bool IsValidCrowdVote()
    {
        return ProtocolVersion == CurrentProtocolVersion
            && State is null
            && Tally is null
            && Votes is { Count: 1 }
            && !string.IsNullOrWhiteSpace(Votes[0])
            && !string.IsNullOrWhiteSpace(SessionId);
    }

    public bool IsValidPlayerMessage()
    {
        if (ProtocolVersion != CurrentProtocolVersion
            || Votes is not null
            || string.IsNullOrWhiteSpace(SessionId))
        {
            return false;
        }

        if (State is not null && Tally is null)
        {
            var fixture = State.Fixture;
            return Enum.IsDefined(State.Phase)
                && fixture is not null
                && !string.IsNullOrWhiteSpace(fixture.Id)
                && State.Synthetic == fixture.Synthetic
                && !string.IsNullOrWhiteSpace(State.DatasetId)
                && State.RowCount > 0
                && fixture.CallOptions is { Count: 4 }
                && fixture.CallOptions.All(callId => !string.IsNullOrWhiteSpace(callId))
                && fixture.CallOptions.Distinct(StringComparer.Ordinal).Count() == 4
                && fixture.CallOptions.SequenceEqual(
                    fixture.CallOptions.OrderBy(callId => callId, StringComparer.Ordinal),
                    StringComparer.Ordinal);
        }

        if (State is not null
            || Tally is not { Count: 4 }
            || !Tally.All(row => row is not null
                && !string.IsNullOrWhiteSpace(row.CallId)
                && row.Count >= 0
                && !string.IsNullOrWhiteSpace(row.Percentage))
            || Tally.Select(row => row.CallId).Distinct(StringComparer.Ordinal).Count() != 4
            || !Tally.Select(row => row.CallId).SequenceEqual(
                Tally.Select(row => row.CallId).OrderBy(callId => callId, StringComparer.Ordinal),
                StringComparer.Ordinal))
        {
            return false;
        }

        var total = Tally.Aggregate(0L, (sum, row) => sum + row.Count);
        return Tally.All(row => string.Equals(
            row.Percentage,
            total == 0
                ? "INSUFFICIENT DATA"
                : ((double)row.Count / total).ToString("0.##%", CultureInfo.InvariantCulture),
            StringComparison.Ordinal));
    }
}