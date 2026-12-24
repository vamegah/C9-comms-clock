using System.Text.Json;
using C9CommsClock.Core;
using C9CommsClock.Data;

namespace C9CommsClock.Tests.Property;

internal static class OutcomeTestData
{
    public static OutcomeParameters LoadModel()
    {
        var dataDirectory = Path.Combine(AppContext.BaseDirectory, "data");
        var result = new DatasetLoader().Load(dataDirectory, (_, _) => { });
        return result.OutcomeParameters ?? throw new InvalidOperationException("Validated design parameters were not loaded.");
    }

    public static RoundState ReadState(JsonElement state)
    {
        return new RoundState(
            state.GetProperty("minute").GetInt32(),
            state.GetProperty("gold_diff").GetInt32(),
            state.GetProperty("objective_score_us").GetInt32(),
            state.GetProperty("objective_score_them").GetInt32(),
            state.GetProperty("alive_us").GetInt32(),
            state.GetProperty("alive_them").GetInt32());
    }

    public static OutcomeParameters WithCall(OutcomeParameters parameters, string callId, CallParameters call)
    {
        var calls = parameters.Calls.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        calls[callId] = call;
        return parameters with { Calls = calls };
    }
}