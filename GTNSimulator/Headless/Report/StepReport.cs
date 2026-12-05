using StationSimulator.Contracts.Recordings;

namespace GTNSimulator.Headless.Report;

/// <summary>
///     Rozdiel v priebehu tabule.
/// </summary>
/// <param name="Kind">Zmenený, odobraný alebo pridaný text.</param>
/// <param name="Before">Stav v základe; pri pridanom chýba.</param>
/// <param name="After">Stav v novom zázname; pri odobranom chýba.</param>
public sealed record StepReport(ComparisonStepKind Kind, StateReport? Before, StateReport? After);
