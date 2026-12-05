using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Kolaj stanice.
/// </summary>
internal sealed record TrackInfo(
    [property: Description("Track key, the value of the track field in messages.")] string Key,
    [property: Description("Track name.")] string Name,
    [property: Description("Platform key.")] string? Platform,
    [property: Description("A train can be put on it (it has a track name and a key of at most 4 characters).")] bool Usable,
    [property: Description("The simulator never assigns it (program settings); set_run_track can still use it.")] bool Excluded);
