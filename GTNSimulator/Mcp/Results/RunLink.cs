using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Jazda toho isteho vlaku v inej stanici.
/// </summary>
internal sealed record RunLink(
    [property: Description("Station number.")] int Station,
    [property: Description("Station name.")] string Name,
    [property: Description("Planned arrival there (departure of an originating train).")] DateTime FirstPlanned);
