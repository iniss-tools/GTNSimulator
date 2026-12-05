using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok planovania dna.
/// </summary>
internal sealed record PlanResult(
    PlanSummary Plan,
    [property: Description("Scenario changes that could not be applied, with the reason.")] IReadOnlyList<string> ScenarioFailures);
