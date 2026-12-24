using System.Text.Json;
using System.Text.Json.Serialization;

namespace C9CommsClock.UI;

public sealed record EnglishStrings(
    [property: JsonPropertyName("reveal_disclaimer")] string RevealDisclaimer,
    [property: JsonPropertyName("no_call_selected")] string NoCallSelected,
    [property: JsonPropertyName("model_unavailable")] string ModelUnavailable)
{
    public static EnglishStrings Load(string path)
    {
        using var stream = File.OpenRead(path);
        var strings = JsonSerializer.Deserialize<EnglishStrings>(stream)
            ?? throw new InvalidDataException("The English UI strings file is empty.");
        if (string.IsNullOrWhiteSpace(strings.RevealDisclaimer)
            || string.IsNullOrWhiteSpace(strings.NoCallSelected)
            || string.IsNullOrWhiteSpace(strings.ModelUnavailable))
        {
            throw new InvalidDataException("The English UI strings file is missing a required string.");
        }

        return strings;
    }
}