using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vlak presunuty z vylucenej kolaje.
/// </summary>
internal sealed record TrackMove(
    [property: Description("Train number.")] string Train,
    [property: Description("Planned arrival (departure of an originating train).")] DateTime FirstPlanned,
    [property: Description("New track.")] string Track);
