using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok close_track.
/// </summary>
internal sealed record ClosureResult(
    [property: Description("Station number.")] int Station,
    [property: Description("Closed track.")] string Track,
    [property: Description("Start of the closure.")] DateTime From,
    [property: Description("End of the closure.")] DateTime To,
    [property: Description("Trains moved to another track.")] IReadOnlyList<TrackMove> Moved,
    [property: Description("Trains that stay on the closed track.")] IReadOnlyList<RunFailure> Failed);
