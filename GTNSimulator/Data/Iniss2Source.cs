using GVDEditor.Domain.Entities;
using ToolsCore.Iniss2.Grafikon;

namespace GTNSimulator.Data;

/// <summary>
///     Údaje grafikonu INISS2, ktoré sa do entít GVDEditora nezmestia: číslo vlaku pri príchode a odchode, koľaj
///     podľa dňa a nastavenia servera.
/// </summary>
public sealed class Iniss2Source
{
    private readonly StationTimetable _timetable;
    private readonly IReadOnlyList<Track> _tracks;
    private readonly IReadOnlyDictionary<int, Iniss2TrainCall> _calls;

    internal Iniss2Source(StationTimetable timetable, IReadOnlyList<Track> tracks, IReadOnlyDictionary<int, Iniss2TrainCall> calls,
        int gtnPort, Func<DateOnly, string> gtnLogFile)
    {
        _timetable = timetable;
        _tracks = tracks;
        _calls = calls;
        GtnPort = gtnPort > 0 ? gtnPort : null;
        GtnLogFile = gtnLogFile;
    }

    /// <summary>
    ///     Port, na ktorom server počúva správy GTN, alebo <see langword="null" />, ak ich má vypnuté.
    /// </summary>
    public int? GtnPort { get; }

    /// <summary>
    ///     Vráti log správ GTN zo zadaného dňa.
    /// </summary>
    public Func<DateOnly, string> GtnLogFile { get; }

    /// <summary>
    ///     Názov grafikonu, do ktorého stanica patrí.
    /// </summary>
    public string Group => _timetable.Group.Name;

    /// <summary>
    ///     Stanica je zastávka - viď <see cref="Iniss2Station.IsStop" />.
    /// </summary>
    public bool IsStop => _timetable.Station.Flags.HasFlag(DirListItemFlags.Stop);

    /// <summary>
    ///     Vráti jazdu vlaku po trase, ku ktorej patrí zastavenie v zadaný deň.
    /// </summary>
    /// <param name="train">Vlak.</param>
    /// <param name="day">Deň, keď vlak ide stanicou.</param>
    /// <returns>Jazda vlaku.</returns>
    public TrainJourney Journey(Train train, DateTime day)
    {
        ArgumentNullException.ThrowIfNull(train);

        var entry = _calls[train.ID];

        return new TrainJourney(entry.GrafikonTrain, entry.Variant, DateOnly.FromDateTime(day).AddDays(-entry.DayOffset));
    }

    /// <summary>
    ///     Vráti číslo, ktorým vlak vychádza z prvej stanice svojej varianty. Je rovnaké vo všetkých staniciach trasy
    ///     a nezávisí od poradia vlakov v súbore <c>GV.XML</c>, takže sa podľa neho dá jazde odvodiť stabilný seed.
    /// </summary>
    /// <param name="train">Vlak.</param>
    /// <returns>Prvé číslo vlaku na trase, ak ho trasa nemá, číslo v stanici.</returns>
    public string JourneyNumber(Train train)
    {
        ArgumentNullException.ThrowIfNull(train);

        var call = _calls[train.ID].Call;

        return call.Variant.Stops.FirstOrDefault(stop => stop.Number.Length > 0)?.Number ?? call.Number;
    }

    /// <summary>
    ///     Vráti poradie zastavenia v trase varianty. Podľa neho idú zastavenia jednej jazdy za sebou.
    /// </summary>
    /// <param name="train">Vlak.</param>
    /// <returns>Index bodu trasy.</returns>
    public int StopIndex(Train train)
    {
        ArgumentNullException.ThrowIfNull(train);

        return _calls[train.ID].Call.Index;
    }

    /// <summary>
    ///     Vráti číslo vlaku pri príchode.
    /// </summary>
    /// <param name="train">Vlak.</param>
    /// <returns>Číslo vlaku.</returns>
    public string ArrivalNumber(Train train)
    {
        ArgumentNullException.ThrowIfNull(train);

        return _calls[train.ID].Call.ArrivalNumber;
    }

    /// <summary>
    ///     Vráti číslo vlaku pri odchode. V cieľovej stanici je to číslo pri príchode.
    /// </summary>
    /// <param name="train">Vlak.</param>
    /// <returns>Číslo vlaku.</returns>
    public string DepartureNumber(Train train)
    {
        ArgumentNullException.ThrowIfNull(train);

        return _calls[train.ID].Call.Number;
    }

    /// <summary>
    ///     Nájde koľaj vlaku v zadaný deň rovnako ako server.
    /// </summary>
    /// <param name="train">Vlak.</param>
    /// <param name="day">Deň, keď vlak ide stanicou.</param>
    /// <returns>Koľaj, alebo <see langword="null" />, ak ju vlak v ten deň nemá alebo stanica taký kľúč nepozná.</returns>
    public Track? TrackOn(Train train, DateTime day)
    {
        ArgumentNullException.ThrowIfNull(train);

        var entry = _calls[train.ID];
        var run = DateOnly.FromDateTime(day).AddDays(-entry.DayOffset);

        if (_timetable.PositionFor(entry.Call, run) is not { } position)
            return null;

        var key = train.Arrival.HasValue && position.ArrivalTrack.Length > 0 ? position.ArrivalTrack : position.DepartureTrack;

        return Track.GetFromID(_tracks, key);
    }
}
