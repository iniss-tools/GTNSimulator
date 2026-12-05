using StationSimulator.Contracts.Recordings;

namespace GTNSimulator.Headless.Report;

/// <summary>
///     Tabuľa, ktorá sa od základu líši.
/// </summary>
/// <param name="Id">Tabuľa <c>linka-adresa</c>.</param>
/// <param name="Name">Názov tabule.</param>
/// <param name="Result">Výsledok porovnania tabule.</param>
/// <param name="Steps">Rozdiely v poradí - bez rovnakých krokov.</param>
public sealed record BoardReport(string Id, string Name, BoardDifference Result, IReadOnlyList<StepReport> Steps);
