using System.Text.Json.Serialization;
using GTNSimulator.Data;

namespace GTNSimulator.Simulation;

/// <summary>
///     Scenár dňa - všetko, čo treba na zopakovanie rovnakého dňa: stanica, deň, nastavenia modelu náhody
///     (seed) a ručné zmeny jázd. Vylosované hodnoty sa neukladajú - rovnaký seed ich vylosuje znova. Scenár jednej
///     stanice má <see cref="StationId" /> a <see cref="ExcludedTracks" />, scenár viacerých staníc servera INISS2
///     zoznam <see cref="Stations" /> a zmeny so stanicou.
/// </summary>
public sealed record DayScenario
{
    /// <summary>
    ///     Identifikátor stanice z grafikonu - len v scenári jednej stanice.
    /// </summary>
    [JsonPropertyName("station")]
    public int? StationId { get; init; }

    /// <summary>
    ///     Stanice scenára viacerých staníc v poradí zo zoznamu grafikonov.
    /// </summary>
    [JsonPropertyName("stations")]
    public IReadOnlyList<ScenarioStation>? Stations { get; init; }

    /// <summary>
    ///     Identifikátory staníc scenára - jednej aj viacerých.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<int> StationIds =>
        Stations is not null ? Stations.Select(station => station.Id).ToList() : StationId is { } id ? [id] : [];

    /// <summary>
    ///     Simulovaný deň.
    /// </summary>
    [JsonPropertyName("day")]
    public DateOnly Day { get; init; }

    /// <summary>
    ///     Od kedy sa deň simuluje.
    /// </summary>
    [JsonPropertyName("from")]
    public TimeOnly From { get; init; }

    /// <summary>
    ///     Seed generátora náhody.
    /// </summary>
    [JsonPropertyName("seed")]
    public int Seed { get; init; }

    /// <summary>
    ///     Losovať pre každý vlak zvlášť (<see cref="SimulationOptions.PerTrainRandom" />). Starý scenár ho nemá - jedna
    ///     stanica sa vylosuje jedným generátorom ako pri jeho uložení.
    /// </summary>
    [JsonPropertyName("perTrainRandom"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PerTrainRandom { get; init; }

    /// <summary>
    ///     Pravdepodobnosť príchodu načas v percentách.
    /// </summary>
    [JsonPropertyName("onTimePercent")]
    public int OnTimePercent { get; init; }

    /// <summary>
    ///     Stredné meškanie v minútach.
    /// </summary>
    [JsonPropertyName("meanDelayMinutes")]
    public double MeanDelayMinutes { get; init; }

    /// <summary>
    ///     Pravdepodobnosť zmeny koľaje v percentách.
    /// </summary>
    [JsonPropertyName("trackChangePercent")]
    public int TrackChangePercent { get; init; }

    /// <summary>
    ///     Pravdepodobnosť dôvodu meškania v percentách.
    /// </summary>
    [JsonPropertyName("delayReasonPercent")]
    public int DelayReasonPercent { get; init; }

    /// <summary>
    ///     Predstih vjazdovej vlakovej cesty v minútach.
    /// </summary>
    [JsonPropertyName("entryRouteLeadMinutes")]
    public double EntryRouteLeadMinutes { get; init; }

    /// <summary>
    ///     Predstih odchodovej vlakovej cesty v minútach.
    /// </summary>
    [JsonPropertyName("exitRouteLeadMinutes")]
    public double ExitRouteLeadMinutes { get; init; }

    /// <summary>
    ///     Koľaje vylúčené z prideľovania - v scenári jednej stanice.
    /// </summary>
    [JsonPropertyName("excludedTracks")]
    public IReadOnlyList<string>? ExcludedTracks { get; init; } = [];

    /// <summary>
    ///     Ručné zmeny jázd.
    /// </summary>
    [JsonPropertyName("changes")]
    public IReadOnlyList<RunChange> Changes { get; init; } = [];

    /// <summary>
    ///     Zachytí scenár z naplánovaného dňa.
    /// </summary>
    /// <param name="stationId">Identifikátor stanice.</param>
    /// <param name="day">Deň.</param>
    /// <param name="from">Od kedy sa simuluje.</param>
    /// <param name="options">Nastavenia simulácie, s ktorými sa deň naplánoval.</param>
    /// <param name="runs">Jazdy dňa.</param>
    /// <returns>Scenár.</returns>
    public static DayScenario Capture(int stationId, DateTime day, DateTime from, SimulationOptions options, IEnumerable<TrainRun> runs)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(runs);

        return new DayScenario
        {
            StationId = stationId,
            Day = DateOnly.FromDateTime(day),
            From = TimeOnly.FromDateTime(from),
            Seed = options.Seed,
            PerTrainRandom = options.PerTrainRandom,
            OnTimePercent = Percent(options.OnTimeProbability),
            MeanDelayMinutes = options.MeanDelayMinutes,
            TrackChangePercent = Percent(options.TrackChangeProbability),
            DelayReasonPercent = Percent(options.DelayReasonProbability),
            EntryRouteLeadMinutes = options.EntryRouteLead.TotalMinutes,
            ExitRouteLeadMinutes = options.ExitRouteLead.TotalMinutes,
            ExcludedTracks = options.ExcludedTracksOf(stationId).Order(StringComparer.OrdinalIgnoreCase).ToList(),
            Changes = runs.Where(run => run.IsChanged).Select(RunChange.Of).ToList()
        };
    }

    /// <summary>
    ///     Zachytí scenár z naplánovaného dňa. Jedna stanica dá rovnaký scenár ako doteraz, viac staníc zoznam staníc
    ///     a zmeny so stanicou a plánovaným časom.
    /// </summary>
    /// <param name="stations">Simulované stanice.</param>
    /// <param name="day">Deň.</param>
    /// <param name="from">Od kedy sa simuluje.</param>
    /// <param name="options">Nastavenia simulácie, s ktorými sa deň naplánoval.</param>
    /// <param name="runs">Jazdy dňa.</param>
    /// <returns>Scenár.</returns>
    public static DayScenario Capture(GvdStations stations, DateTime day, DateTime from, SimulationOptions options, IEnumerable<TrainRun> runs)
    {
        ArgumentNullException.ThrowIfNull(stations);

        var single = Capture(stations.First.StationId, day, from, options, runs);
        if (!stations.IsMultiple)
            return single;

        return single with
        {
            StationId = null,
            ExcludedTracks = null,
            Stations = stations.Select(station => new ScenarioStation
            {
                Id = station.StationId,
                ExcludedTracks = options.ExcludedTracksOf(station.StationId).Order(StringComparer.OrdinalIgnoreCase).ToList()
            }).ToList(),
            Changes = runs.Where(run => run.IsChanged).Select(RunChange.AtStation).ToList()
        };
    }

    /// <summary>
    ///     Vylúčené koľaje stanice zo scenára.
    /// </summary>
    /// <param name="stationId">Identifikátor stanice.</param>
    /// <returns>Kľúče koľají, alebo <see langword="null" />, ak stanica v scenári nie je.</returns>
    public IReadOnlyList<string>? ExcludedTracksOf(int stationId) =>
        Stations is not null ? Stations.FirstOrDefault(station => station.Id == stationId)?.ExcludedTracks
        : StationId == stationId ? ExcludedTracks ?? []
        : null;

    /// <summary>
    ///     Nastavenia simulácie zo scenára. Dôvody meškania sa doplnia zo zvukovej banky stanice.
    /// </summary>
    /// <param name="delayReasons">Poradové čísla dôvodov meškania stanice.</param>
    /// <param name="timeFactor">Zrýchlenie času.</param>
    /// <returns>Nastavenia simulácie.</returns>
    public SimulationOptions ToOptions(IEnumerable<int> delayReasons, double timeFactor) => new()
    {
        Seed = Seed,
        PerTrainRandom = PerTrainRandom,
        TimeFactor = timeFactor,
        OnTimeProbability = OnTimePercent / 100.0,
        MeanDelayMinutes = MeanDelayMinutes,
        TrackChangeProbability = TrackChangePercent / 100.0,
        DelayReasonProbability = DelayReasonPercent / 100.0,
        EntryRouteLead = TimeSpan.FromMinutes(EntryRouteLeadMinutes),
        ExitRouteLead = TimeSpan.FromMinutes(ExitRouteLeadMinutes),
        DelayReasons = delayReasons.ToList(),
        ExcludedTrackKeys = new HashSet<string>(ExcludedTracks ?? [], StringComparer.OrdinalIgnoreCase),
        StationExcludedTrackKeys = (Stations ?? []).ToDictionary(station => station.Id,
            ISet<string> (station) => new HashSet<string>(station.ExcludedTracks, StringComparer.OrdinalIgnoreCase))
    };

    /// <summary>
    ///     Nastavenia simulácie zo scenára pre otvorené stanice. Dôvody meškania, rýchlosť a traťová koľaj ostávajú
    ///     z <paramref name="defaults" />. Stanica, ktorá v scenári nie je, má vylúčené koľaje z nastavení programu - okrem
    ///     starej jednej stanice, ktorá ich berie zo scenára.
    /// </summary>
    /// <param name="stations">Otvorené stanice.</param>
    /// <param name="defaults">Nastavenia simulácie podľa nastavení programu.</param>
    /// <param name="excludedTracks">Koľaje stanice vylúčené z plánovania v nastaveniach programu.</param>
    /// <returns>Nastavenia simulácie.</returns>
    public SimulationOptions ToOptions(GvdStations stations, SimulationOptions defaults, Func<GvdData, ISet<string>> excludedTracks)
    {
        ArgumentNullException.ThrowIfNull(stations);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(excludedTracks);

        var options = ToOptions(defaults.DelayReasons, defaults.TimeFactor);
        options.SendLineTrack = defaults.SendLineTrack;
        options.LineTrack = defaults.LineTrack;

        foreach (var station in stations)
        {
            if (ExcludedTracksOf(station.StationId) is { } keys)
                options.StationExcludedTrackKeys[station.StationId] = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
            else if (stations.IsMultiple || Stations is not null)
                options.StationExcludedTrackKeys[station.StationId] = excludedTracks(station);
        }

        return options;
    }

    /// <summary>
    ///     Prenesie ručné zmeny na naplánované jazdy. Každá zmena platí len pre svoju jazdu - meškanie sa do ďalších
    ///     staníc neprenáša, tie majú v scenári vlastnú zmenu. Zmena bez stanice patrí v pláne viacerých staníc
    ///     stanici <see cref="StationId" />, v pláne jednej stanice tej načítanej.
    /// </summary>
    /// <param name="runs">Jazdy dňa naplánované podľa <see cref="ToOptions" />.</param>
    /// <param name="context">Kontext zmeny.</param>
    /// <returns>Zmeny, ktoré sa preniesť nedali, s dôvodom; nenájdený vlak má <see cref="PlanEditError.NotPending" />.</returns>
    public IReadOnlyList<(RunChange Change, PlanEditError Error)> Apply(IReadOnlyList<TrainRun> runs, PlanEditContext context)
    {
        ArgumentNullException.ThrowIfNull(runs);

        var failed = new List<(RunChange, PlanEditError)>();
        var multiple = runs.Select(run => run.Station).Distinct().Skip(1).Any();

        foreach (var change in Changes)
        {
            var run = Find(runs, change, multiple ? StationId : null);
            if (run is null)
            {
                failed.Add((change, PlanEditError.NotPending));
                continue;
            }

            var error = change.ApplyTo(run, context);
            if (error != PlanEditError.None)
                failed.Add((change, error));
        }

        return failed;
    }

    /// <summary>
    ///     Jazda zmeny - pri viacerých jazdách vlaku v stanici podľa plánovaného času. Ak sa grafikon odvtedy zmenil
    ///     a jazda vlaku v stanici je len jedna, platí zmena pre ňu.
    /// </summary>
    private static TrainRun? Find(IReadOnlyList<TrainRun> runs, RunChange change, int? station)
    {
        var candidates = runs.Where(run => change.Matches(run, station)).ToList();

        return change.Planned is { } planned
            ? candidates.Find(run => run.FirstPlanned == planned) ?? (candidates.Count == 1 ? candidates[0] : null)
            : candidates.FirstOrDefault();
    }

    private static int Percent(double probability) => (int)Math.Round(probability * 100);
}
