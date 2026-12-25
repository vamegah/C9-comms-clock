using System.Text.Json;
using System.Text.Json.Serialization;

namespace C9CommsClock.UI;

public sealed record EnglishStrings(
    [property: JsonPropertyName("reveal_disclaimer")] string RevealDisclaimer,
    [property: JsonPropertyName("riot_legal_notice")] string RiotLegalNotice,
    [property: JsonPropertyName("about_legal_heading")] string AboutLegalHeading,
    [property: JsonPropertyName("no_call_selected")] string NoCallSelected,
    [property: JsonPropertyName("model_unavailable")] string ModelUnavailable,
    [property: JsonPropertyName("crowd_title")] string CrowdTitle,
    [property: JsonPropertyName("crowd_connecting")] string CrowdConnecting,
    [property: JsonPropertyName("crowd_connected")] string CrowdConnected,
    [property: JsonPropertyName("crowd_waiting_for_state")] string CrowdWaitingForState,
    [property: JsonPropertyName("crowd_vote_open")] string CrowdVoteOpen,
    [property: JsonPropertyName("crowd_vote_closed")] string CrowdVoteClosed,
    [property: JsonPropertyName("crowd_synthetic_label")] string CrowdSyntheticLabel,
    [property: JsonPropertyName("crowd_row_count_label")] string CrowdRowCountLabel,
    [property: JsonPropertyName("crowd_minute_label")] string CrowdMinuteLabel,
    [property: JsonPropertyName("crowd_gold_difference_label")] string CrowdGoldDifferenceLabel,
    [property: JsonPropertyName("crowd_objectives_label")] string CrowdObjectivesLabel,
    [property: JsonPropertyName("crowd_alive_label")] string CrowdAliveLabel,
    [property: JsonPropertyName("crowd_map_zone_label")] string CrowdMapZoneLabel,
    [property: JsonPropertyName("crowd_vote_count_label")] string CrowdVoteCountLabel,
    [property: JsonPropertyName("crowd_vote_percentage_label")] string CrowdVotePercentageLabel)
{
    public static EnglishStrings Load(string path)
    {
        using var stream = File.OpenRead(path);
        var strings = JsonSerializer.Deserialize<EnglishStrings>(stream)
            ?? throw new InvalidDataException("The English UI strings file is empty.");
        if (string.IsNullOrWhiteSpace(strings.RevealDisclaimer)
            || string.IsNullOrWhiteSpace(strings.RiotLegalNotice)
            || string.IsNullOrWhiteSpace(strings.AboutLegalHeading)
            || string.IsNullOrWhiteSpace(strings.NoCallSelected)
            || string.IsNullOrWhiteSpace(strings.ModelUnavailable)
            || string.IsNullOrWhiteSpace(strings.CrowdTitle)
            || string.IsNullOrWhiteSpace(strings.CrowdConnecting)
            || string.IsNullOrWhiteSpace(strings.CrowdConnected)
            || string.IsNullOrWhiteSpace(strings.CrowdWaitingForState)
            || string.IsNullOrWhiteSpace(strings.CrowdVoteOpen)
            || string.IsNullOrWhiteSpace(strings.CrowdVoteClosed)
            || string.IsNullOrWhiteSpace(strings.CrowdSyntheticLabel)
            || string.IsNullOrWhiteSpace(strings.CrowdRowCountLabel)
            || string.IsNullOrWhiteSpace(strings.CrowdMinuteLabel)
            || string.IsNullOrWhiteSpace(strings.CrowdGoldDifferenceLabel)
            || string.IsNullOrWhiteSpace(strings.CrowdObjectivesLabel)
            || string.IsNullOrWhiteSpace(strings.CrowdAliveLabel)
            || string.IsNullOrWhiteSpace(strings.CrowdMapZoneLabel)
            || string.IsNullOrWhiteSpace(strings.CrowdVoteCountLabel)
            || string.IsNullOrWhiteSpace(strings.CrowdVotePercentageLabel))
        {
            throw new InvalidDataException("The English UI strings file is missing a required string.");
        }

        return strings;
    }
}