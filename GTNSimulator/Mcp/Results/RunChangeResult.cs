using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok zmeny jazdy.
/// </summary>
internal sealed record RunChangeResult(
    [property: Description("The run after the change.")] RunItem Run,
    [property: Description("Runs of the train in the following simulated stations; a delay change carries over to them.")] IReadOnlyList<RunItem> Following);
