using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Simulovana stanica.
/// </summary>
internal sealed record StationSummary(
    [property: Description("Station number, the station parameter of other tools.")] int Station,
    [property: Description("Station name (INISS2: station folder).")] string Name,
    [property: Description("Station field of GTN messages (6 characters).")] string Field,
    [property: Description("Trains in the station timetable.")] int Trains,
    [property: Description("Tracks a train can be put on.")] int UsableTracks,
    [property: Description("Tracks the simulator never assigns (program settings).")] IReadOnlyList<string> ExcludedTracks);
