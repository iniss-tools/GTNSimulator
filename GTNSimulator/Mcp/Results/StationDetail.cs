using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok get_station.
/// </summary>
internal sealed record StationDetail(
    [property: Description("Station number.")] int Station,
    [property: Description("Station name.")] string Name,
    [property: Description("Station field of GTN messages.")] string Field,
    [property: Description("Tracks of the station.")] IReadOnlyList<TrackInfo> Tracks,
    [property: Description("Delay reasons of the station sound bank (INISS 3.39 only; INISS2 does not take message 0805).")] IReadOnlyList<ReasonInfo> DelayReasons);
