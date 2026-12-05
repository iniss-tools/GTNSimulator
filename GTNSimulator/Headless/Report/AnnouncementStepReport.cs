using StationSimulator.Contracts.Recordings;

namespace GTNSimulator.Headless.Report;

/// <summary>
///     Rozdiel v postupnosti hlásení.
/// </summary>
/// <param name="Kind">Zmenené, odobrané alebo pridané hlásenie.</param>
/// <param name="Before">Hlásenie v základe; pri pridanom chýba.</param>
/// <param name="After">Hlásenie v novom zázname; pri odobranom chýba.</param>
public sealed record AnnouncementStepReport(ComparisonStepKind Kind, AnnouncementStateReport? Before, AnnouncementStateReport? After);
