using StationSimulator.Contracts.Recordings;

namespace GTNSimulator.Headless.Report;

/// <summary>
///     Kanál ústredne AK Signal alebo fronta rozhlasu vzdialeného INISSu, ktorej hlásenia sa od základu líšia.
/// </summary>
/// <param name="Id">Zariadenie <c>linka-adresa</c>.</param>
/// <param name="Name">Názov zariadenia.</param>
/// <param name="Channel">Kanál ústredne AKSIGNALUH (1, 2), rozhlas AKSIGNAL a vzdialený INISS 0.</param>
/// <param name="Queue">Fronta vzdialeného INISSu (<c>""</c> = jediná fronta); <see langword="null" /> = ústredňa.</param>
/// <param name="Result">Výsledok porovnania postupnosti hlásení.</param>
/// <param name="Steps">Rozdiely v poradí - bez rovnakých hlásení.</param>
public sealed record AnnouncementReport(
    string Id,
    string Name,
    int Channel,
    string? Queue,
    BoardDifference Result,
    IReadOnlyList<AnnouncementStepReport> Steps);
