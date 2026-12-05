using System.Security.Cryptography;
using System.Text;
using GTNSimulator.Simulation;

namespace GTNSimulator.Headless;

/// <summary>
///     Odtlačky plánu dňa do poznámky záznamu: grafikon (vlaky, čísla, pravidelné časy a koľaje) a vylosovaný plán
///     (meškania, koľaje, dôvody, vynechané vlaky). Porovnaním so základom sa rozlíši zmena grafikonu od iného losovania
///     a od zmeny, ktorú spôsobil len INISS.
/// </summary>
public static class PlanFingerprint
{
    /// <summary>
    ///     Odtlačok vlakov grafikonu v simulovanom dni.
    /// </summary>
    /// <param name="runs">Jazdy dňa.</param>
    /// <returns>Šestnásť šestnástkových číslic.</returns>
    public static string Timetable(IEnumerable<TrainRun> runs) => Hash(runs, run => string.Join(';',
        run.Station.StationId.ToString(CultureInfo.InvariantCulture), run.Train.Number, run.ArrivalNumber, run.DepartureNumber,
        Time(run.PlannedArrival), Time(run.PlannedDeparture), run.Station.TrackOn(run.Train, run.StationDay)?.Key ?? ""));

    /// <summary>
    ///     Odtlačok vylosovaného plánu s ručnými zmenami (scenár).
    /// </summary>
    /// <param name="runs">Jazdy dňa.</param>
    /// <returns>Šestnásť šestnástkových číslic.</returns>
    public static string Plan(IEnumerable<TrainRun> runs) => Hash(runs, run => string.Join(';',
        run.Station.StationId.ToString(CultureInfo.InvariantCulture), run.Train.Number, Time(run.PlannedArrival), Time(run.PlannedDeparture),
        run.ArrivalDelay.Ticks.ToString(CultureInfo.InvariantCulture), run.DepartureDelay.Ticks.ToString(CultureInfo.InvariantCulture),
        run.Track?.Key ?? "", run.DelayReason.ToString(CultureInfo.InvariantCulture), run.Suppressed ? "1" : "0"));

    private static string Time(DateTime? time) => time?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "";

    private static string Hash(IEnumerable<TrainRun> runs, Func<TrainRun, string> line)
    {
        ArgumentNullException.ThrowIfNull(runs);

        // poradie jazd nezavisi od poradia vlakov v subore grafikonu
        var text = string.Join('\n', runs.Select(line).Order(StringComparer.Ordinal));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexStringLower(hash.AsSpan(0, 8));
    }
}
