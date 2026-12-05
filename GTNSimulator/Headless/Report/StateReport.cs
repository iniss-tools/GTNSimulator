namespace GTNSimulator.Headless.Report;

/// <summary>
///     Čo tabuľa ukazovala v jednom zázname.
/// </summary>
/// <param name="Offset">Čas od začiatku záznamu [s].</param>
/// <param name="Time">Virtuálny čas simulácie, ktorý tomu zodpovedá.</param>
/// <param name="Rows">Riadky textu zhora.</param>
public sealed record StateReport(double Offset, DateTime Time, IReadOnlyList<string> Rows);
