using System.Text.Json.Serialization;

namespace GTNSimulator.Simulation;

/// <summary>
///     Stanica scenára, ktorý simuluje viac staníc servera INISS2 naraz.
/// </summary>
public sealed record ScenarioStation
{
    /// <summary>
    ///     Identifikátor stanice z grafikonu.
    /// </summary>
    [JsonPropertyName("id")]
    public int Id { get; init; }

    /// <summary>
    ///     Koľaje stanice vylúčené z prideľovania.
    /// </summary>
    [JsonPropertyName("excludedTracks")]
    public IReadOnlyList<string> ExcludedTracks { get; init; } = [];
}
