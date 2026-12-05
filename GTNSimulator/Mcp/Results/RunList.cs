using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok list_runs.
/// </summary>
internal sealed record RunList(
    [property: Description("Planned day.")] DateOnly Day,
    [property: Description("Current virtual time.")] DateTime VirtualTime,
    [property: Description("Runs matching the filter.")] int Total,
    IReadOnlyList<RunItem> Runs);
