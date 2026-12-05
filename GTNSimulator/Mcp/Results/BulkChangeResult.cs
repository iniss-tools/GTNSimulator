using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok hromadnej zmeny.
/// </summary>
internal sealed record BulkChangeResult(
    [property: Description("Runs changed.")] int Changed,
    [property: Description("Runs that could not be changed.")] IReadOnlyList<RunFailure> Failed);
