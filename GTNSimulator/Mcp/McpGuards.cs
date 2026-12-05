using GTNSimulator.Data;
using GTNSimulator.Simulation;
using GVDEditor.Domain.Entities;
using ModelContextProtocol;

namespace GTNSimulator.Mcp;

/// <summary>
///     Spoločné kontroly nástrojov: otvorený grafikon, naplánovaný deň, stanica, jazda a koľaj podľa parametrov agenta.
///     Chyba je <see cref="McpException" /> s kódom a radou, čo má agent urobiť.
/// </summary>
internal static class McpGuards
{
    /// <summary>
    ///     Popis parametra stanice.
    /// </summary>
    public const string StationDescription = "Station: its number or name from get_status; may be omitted when one station is simulated.";

    /// <summary>
    ///     Popis parametra vlaku.
    /// </summary>
    public const string TrainDescription = "Train number (on arrival or departure).";

    /// <summary>
    ///     Popis parametra, ktorý rozlíši viac jázd vlaku v stanici.
    /// </summary>
    public const string AtDescription = "Planned arrival or departure of the run, only when the train runs through the station more than once in the plan.";

    /// <summary>
    ///     Otvorený grafikon.
    /// </summary>
    public static GvdStations Stations(ISimulatorHost host) =>
        host.Stations ?? throw new McpException("gvd.notOpen: No timetable is open in GTNSimulator; open one with open_gvd or ask the user.");

    /// <summary>
    ///     Jadro s naplánovaným dňom.
    /// </summary>
    public static SimulationEngine Plan(ISimulatorHost host)
    {
        Stations(host);
        return host.Engine is { Runs: not null, Timeline: not null } engine
            ? engine
            : throw new McpException("plan.none: No day is planned; plan one with plan_day or run_now.");
    }

    /// <summary>
    ///     Jazdy naplánovaného dňa.
    /// </summary>
    public static IReadOnlyList<TrainRun> Runs(SimulationEngine engine) => engine.Runs ?? [];

    /// <summary>
    ///     Stanica podľa čísla alebo názvu; bez stanice jediná simulovaná.
    /// </summary>
    public static GvdData Station(GvdStations stations, string? station)
    {
        if (string.IsNullOrWhiteSpace(station))
            return stations.IsMultiple
                ? throw new McpException($"station.required: Several stations are simulated; give one of: {List(stations)}.")
                : stations.First;

        return Find(stations, station) ?? throw new McpException($"station.notFound: Station '{station}' is not simulated; stations: {List(stations)}.");
    }

    /// <summary>
    ///     Stanica podľa čísla alebo názvu, ak je zadaná.
    /// </summary>
    public static GvdData? OptionalStation(GvdStations stations, string? station) =>
        string.IsNullOrWhiteSpace(station) ? null : Station(stations, station);

    /// <summary>
    ///     Jazda vlaku v pláne podľa čísla, stanice a plánovaného času.
    /// </summary>
    public static TrainRun Run(SimulationEngine engine, GvdStations stations, string train, string? station, DateTime? at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(train);

        var place = OptionalStation(stations, station);
        var number = train.Trim();
        var candidates = Runs(engine)
            .Where(run => IsTrain(run, number) && (place is null || ReferenceEquals(run.Station, place)))
            .Where(run => at is not { } time || run.PlannedArrival == time || run.PlannedDeparture == time)
            .ToList();

        return candidates.Count switch
        {
            1 => candidates[0],
            0 => throw new McpException($"run.notFound: Train {number} has no run in the planned day{(place is null ? "" : " at " + Name(place))}"
                                        + (at is null ? "" : string.Create(CultureInfo.InvariantCulture, $" planned at {at:yyyy-MM-ddTHH:mm:ss}"))
                                        + "; use list_runs."),
            _ => throw new McpException($"run.ambiguous: Train {number} has several runs: "
                                        + string.Join(", ", candidates.Select(run =>
                                            string.Create(CultureInfo.InvariantCulture, $"{Name(run.Station)} {run.FirstPlanned:yyyy-MM-ddTHH:mm}")))
                                        + "; give station and, if needed, at.")
        };
    }

    /// <summary>
    ///     Číslo vlaku patrí jazde - číslo z grafikonu, pri príchode alebo pri odchode.
    /// </summary>
    public static bool IsTrain(TrainRun run, string number) =>
        string.Equals(run.Train.Number, number, StringComparison.OrdinalIgnoreCase)
        || string.Equals(run.ArrivalNumber, number, StringComparison.OrdinalIgnoreCase)
        || string.Equals(run.DepartureNumber, number, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Koľaj stanice podľa kľúča.
    /// </summary>
    public static Track FindTrack(GvdData station, string track)
    {
        var key = track.Trim();
        return station.Tracks.FirstOrDefault(candidate => candidate != Track.None && candidate.Key == key)
               ?? station.Tracks.FirstOrDefault(candidate => candidate != Track.None
                                                             && string.Equals(candidate.Key, key, StringComparison.OrdinalIgnoreCase))
               ?? throw new McpException($"track.notFound: Station {Name(station)} has no track '{track}'; tracks: "
                                         + string.Join(", ", station.Tracks.Where(TrackAllocator.CanUse).Select(candidate => candidate.Key)) + ".");
    }

    /// <summary>
    ///     Zmena jazdy sa nedala urobiť - chyba s kódom a popisom pre agenta.
    /// </summary>
    public static McpException EditFailed(TrainRun run, PlanEditError error) =>
        new($"edit.{McpText.Of(error)}: Train {run.Train.Number} at {Name(run.Station)}: {McpText.Describe(error)}");

    /// <summary>
    ///     Názov stanice pre agenta - číslo a názov.
    /// </summary>
    public static string Name(GvdData station) => $"{station.StationId} {station.Info.ThisStation.Name}";

    private static GvdData? Find(GvdStations stations, string station)
    {
        var text = station.Trim();
        return stations.FirstOrDefault(candidate => candidate.StationId.ToString(CultureInfo.InvariantCulture) == text
                                                    || string.Equals(candidate.Info.ThisStation.Name, text, StringComparison.OrdinalIgnoreCase)
                                                    || string.Equals(Name(candidate), text, StringComparison.OrdinalIgnoreCase));
    }

    private static string List(GvdStations stations) => string.Join(", ", stations.Select(Name));
}
