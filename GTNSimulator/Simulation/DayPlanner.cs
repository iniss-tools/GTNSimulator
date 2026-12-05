using GVDEditor.Domain.Entities;
using GTNSimulator.Data;
using GTNSimulator.Properties;
using GTNSimulator.Tools;

namespace GTNSimulator.Simulation;

/// <summary>
///     Zostaví plán jedného dňa: pre každý vlak grafikonu vylosuje meškanie a koľaj a vyrobí udalosti,
///     ktoré sa počas dňa odošlú INISSu.
/// </summary>
public sealed class DayPlanner
{
    private readonly GvdStations _stations;
    private readonly SimulationOptions _options;

    /// <summary>
    ///     Vytvorí plánovač nad grafikonom jednej stanice.
    /// </summary>
    /// <param name="gvd">Načítaný grafikon.</param>
    /// <param name="options">Nastavenia simulácie.</param>
    public DayPlanner(GvdData gvd, SimulationOptions options)
        : this(new GvdStations(gvd ?? throw new ArgumentNullException(nameof(gvd))), options)
    {
    }

    /// <summary>
    ///     Vytvorí plánovač nad stanicami grafikonu.
    /// </summary>
    /// <param name="stations">Simulované stanice.</param>
    /// <param name="options">Nastavenia simulácie.</param>
    public DayPlanner(GvdStations stations, SimulationOptions options)
    {
        _stations = stations ?? throw new ArgumentNullException(nameof(stations));
        _options = options ?? throw new ArgumentNullException(nameof(options));

        _options.Validate();
    }

    /// <summary>
    ///     Vlaky, ktoré posledné plánovanie vynechalo, lebo v ten deň ide viac záznamov s rovnakým číslom.
    /// </summary>
    /// <remarks>
    ///     INISS páruje správy s vlakom iba podľa čísla a stanice, takže z niekoľkých záznamov s rovnakým
    ///     číslom vezme ten svoj prvý. Overené naživo na vlaku 617 v grafikone Košíc, ktorý je v grafikone
    ///     dvakrát - ako končiaci a ako prechádzajúci pod pokračovaním 964. Správa poslaná podľa toho druhého
    ///     dostala od INISSu meškanie 43 minút, lebo si ju porovnal s časom toho prvého. Simulátor preto
    ///     posiela iba jednu súvislú sadu udalostí na číslo vlaku - záznam s najnižším identifikátorom,
    ///     rovnako ako si ho vyberá INISS. Server INISS2 páruje aj podľa pravidelného času, takže vlaky s rovnakým
    ///     číslom v inom čase sú rôzne jazdy.
    /// </remarks>
    public IReadOnlyList<SkippedTrain> SkippedDuplicates { get; private set; } = [];

    /// <summary>
    ///     Autobusy, ktoré posledné plánovanie vynechalo - viď <see cref="GvdData.IsBus" />.
    /// </summary>
    /// <remarks>
    ///     INISS pri párovaní správy s vlakom preskakuje vlaky druhu <c>Bus</c>, takže by každú správu o nich
    ///     odmietol s <c>train … not found</c>. Vlak s rovnakým číslom, ktorý autobusom nie je, sa ďalej páruje.
    /// </remarks>
    public IReadOnlyList<SkippedTrain> SkippedBuses { get; private set; } = [];

    /// <summary>
    ///     Naplánuje jeden deň. Rovnaký deň a rovnaký <see cref="SimulationOptions.Seed" /> dajú vždy rovnaký
    ///     výsledok.
    /// </summary>
    /// <remarks>
    ///     Pri viacerých staniciach patrí do dňa každý vlak, ktorý v ten deň ide niektorou stanicou, a to vo všetkých
    ///     staniciach svojej trasy - aj tých pred polnocou a po nej. Meškanie sa vylosuje v prvej stanici trasy a ďalšie
    ///     stanice z neho vychádzajú (<see cref="DelayModel.NextLineDelay" />). Každá jazda vlaku má vlastný generátor
    ///     náhody odvodený zo seedu, čísla vlaku a dňa jazdy (<see cref="TrainSeed" />), takže pridanie stanice alebo
    ///     vlaku zmení len vlaky, ktorých sa týka, a vlak cez polnoc má v pláne oboch dní rovnaké meškanie. Jedna stanica
    ///     sa plánuje rovnako ako predtým jedným generátorom v poradí vlakov, s <see cref="SimulationOptions.PerTrainRandom" />
    ///     ako viac staníc po vlakoch.
    /// </remarks>
    /// <param name="day">Deň, ktorý sa má naplánovať.</param>
    /// <returns>Jazdy vlakov zoradené podľa prvej udalosti.</returns>
    public IReadOnlyList<TrainRun> Plan(DateTime day)
    {
        var buses = new List<SkippedTrain>();
        var duplicates = new List<SkippedTrain>();

        var runs = _stations.IsMultiple ? PlanStations(day, buses, duplicates) : PlanStation(day, buses, duplicates);

        SkippedBuses = buses;
        SkippedDuplicates = duplicates;

        return runs;
    }

    private List<TrainRun> PlanStation(DateTime day, List<SkippedTrain> buses, List<SkippedTrain> duplicates)
    {
        var station = _stations.First;
        var random = new Random(_options.Seed);
        var delays = new DelayModel(_options, random);
        var allocator = CreateAllocator(station);

        var runs = Candidates(station, day, buses, duplicates)
            .OrderBy(run => run.FirstPlanned)
            .ThenBy(run => run.Train.ID)
            .ToList();

        foreach (var run in runs)
        {
            // po vlakoch: kazda jazda vlastny generator - pridanie alebo zrusenie vlaku nezmeni losy ostatnych
            if (_options.PerTrainRandom)
            {
                random = new Random(RunSeed(run));
                delays = new DelayModel(_options, random);
            }

            AssignDelays(run, delays);
            AssignDelayReason(run, random);
            AssignTrack(run, station.TrackOn(run.Train, day), allocator, random);

            run.Drawn = run.Current;
            run.ResetEvents(RunEvents.Build(run, _options));
        }

        return runs;
    }

    private List<TrainRun> PlanStations(DateTime day, List<SkippedTrain> buses, List<SkippedTrain> duplicates)
    {
        var allocators = _stations.ToDictionary(station => station, CreateAllocator);
        var journeys = new Dictionary<TrainJourney, List<TrainRun>>();

        // vlak cez polnoc ide niektorymi stanicami den pred alebo po planovanom dni
        foreach (var station in _stations)
        foreach (var offset in new[] { -1, 0, 1 })
        {
            var stationDay = day.AddDays(offset);
            var main = offset == 0;

            foreach (var run in Candidates(station, stationDay, main ? buses : null, main ? duplicates : null))
            {
                var journey = station.Iniss2!.Journey(run.Train, stationDay);
                if (!journeys.TryGetValue(journey, out var calls))
                    journeys[journey] = calls = [];

                calls.Add(run);
            }
        }

        var chains = journeys
            .Where(pair => pair.Value.Exists(run => run.StationDay == day))
            .Select(pair => (Journey: pair.Key, Runs: pair.Value
                .OrderBy(run => run.Station.Iniss2!.StopIndex(run.Train))
                .ThenBy(run => _stations.IndexOf(run.Station))
                .ToList()))
            .OrderBy(chain => chain.Runs[0].FirstPlanned)
            .ThenBy(chain => _stations.IndexOf(chain.Runs[0].Station))
            .ThenBy(chain => chain.Runs[0].Train.ID)
            .ToList();

        foreach (var (journey, runs) in chains)
        {
            var random = new Random(TrainSeed(_options.Seed, runs[0].Station.Iniss2!.JourneyNumber(runs[0].Train), journey.Run));
            var delays = new DelayModel(_options, random);
            TrainRun? previous = null;

            foreach (var run in runs)
            {
                if (previous is null)
                {
                    AssignDelays(run, delays);
                }
                else
                {
                    previous.Next = run;
                    run.Previous = previous;
                    AssignLineDelays(run, previous, delays);
                }

                AssignDelayReason(run, random);
                AssignTrack(run, run.Station.TrackOn(run.Train, run.StationDay), allocators[run.Station], random);

                run.Drawn = run.Current;
                run.ResetEvents(RunEvents.Build(run, _options));
                previous = run;
            }
        }

        return chains
            .SelectMany(chain => chain.Runs)
            .OrderBy(run => run.FirstPlanned)
            .ThenBy(run => _stations.IndexOf(run.Station))
            .ThenBy(run => run.Train.ID)
            .ToList();
    }

    /// <summary>
    ///     Jazdy vlakov stanice v deň - bez autobusov a dvojitých čísel, ktoré sa zapíšu do zoznamov, ak sú zadané.
    /// </summary>
    private static List<TrainRun> Candidates(GvdData station, DateTime day, List<SkippedTrain>? buses, List<SkippedTrain>? duplicates)
    {
        var trains = station.TrainsOn(day).OrderBy(train => train.ID).ToList();

        buses?.AddRange(trains.Where(GvdData.IsBus).Select(train => new SkippedTrain(train, station)));

        var byNumber = trains
            .Where(train => !GvdData.IsBus(train))
            .GroupBy(train => station.IsIniss2 ? (train.Number, train.Arrival, train.Departure) : (train.Number, null, null))
            .ToList();

        duplicates?.AddRange(byNumber.SelectMany(group => group.Skip(1)).Select(train => new SkippedTrain(train, station)));

        return byNumber
            .Select(group => group.First())
            .Select(train => new TrainRun(station, train, day, GvdData.ArrivalOn(train, day), GvdData.DepartureOn(train, day))
            {
                ArrivalNumber = station.ArrivalNumber(train),
                DepartureNumber = station.DepartureNumber(train),
                Iniss2 = station.IsIniss2
            })
            .Where(run => run.PlannedArrival.HasValue || run.PlannedDeparture.HasValue)
            .ToList();
    }

    private TrackAllocator CreateAllocator(GvdData station)
    {
        var allocator = new TrackAllocator(station.Tracks, _options.ExcludedTracksOf(station.StationId));

        if (allocator.Tracks.Count == 0)
            throw new InvalidOperationException(
                _stations.IsMultiple ? Texts.F(Resources.Error_NoTrackLeftIn, station.Info.ThisStation.Name) : Resources.Error_NoTrackLeft);

        return allocator;
    }

    /// <summary>
    ///     Seed jazdy jednej stanice pri losovaní po vlakoch - rovnaký ako pri viacerých staniciach, takže vlak má v prvej
    ///     stanici trasy rovnaké meškanie, či sa simuluje sám alebo s ďalšími.
    /// </summary>
    private int RunSeed(TrainRun run) => run.Station.Iniss2 is { } iniss2
        ? TrainSeed(_options.Seed, iniss2.JourneyNumber(run.Train), iniss2.Journey(run.Train, run.StationDay).Run)
        : TrainSeed(_options.Seed, run.Train.Number, DateOnly.FromDateTime(run.StationDay));

    /// <summary>
    ///     Seed generátora jazdy vlaku - závisí len od seedu simulácie, čísla vlaku a dňa jazdy, nie od ostatných vlakov,
    ///     staníc ani poradia vlakov v grafikone. Dve jazdy s rovnakým číslom v ten istý deň dostanú rovnaký seed, čo
    ///     nevadí - len sa im rovnako vylosuje.
    /// </summary>
    /// <param name="seed">Seed simulácie.</param>
    /// <param name="number">Číslo vlaku (pri INISS2 prvé číslo trasy).</param>
    /// <param name="run">Deň jazdy - deň odchodu z východzej stanice trasy.</param>
    /// <returns>Seed generátora náhody jazdy.</returns>
    public static int TrainSeed(int seed, string number, DateOnly run)
    {
        ArgumentNullException.ThrowIfNull(number);

        var hash = Mix((uint)seed);
        hash = Mix(hash ^ NumberHash(number.Trim()));
        hash = Mix(hash ^ (uint)run.DayNumber);

        return (int)(hash & int.MaxValue);
    }

    // FNV-1a - stabilny medzi behmi programu, na rozdiel od string.GetHashCode
    private static ulong NumberHash(string number)
    {
        var hash = 14695981039346656037UL;
        foreach (var c in number)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }

        return hash;
    }

    // SplitMix64 - stabilny medzi behmi programu, na rozdiel od GetHashCode
    private static ulong Mix(ulong value)
    {
        unchecked
        {
            value += 0x9E3779B97F4A7C15;
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
            return value ^ (value >> 31);
        }
    }

    /// <summary>
    ///     Meškanie v ďalšej stanici trasy - z meškania, s ktorým vlak opustil predchádzajúcu.
    /// </summary>
    private static void AssignLineDelays(TrainRun run, TrainRun previous, DelayModel delays)
    {
        var delay = delays.NextLineDelay(previous.LastDelay, run.FirstPlanned - previous.LastPlanned);

        if (!run.PlannedArrival.HasValue)
        {
            run.DepartureDelay = delay;
            return;
        }

        run.ArrivalDelay = delay;
        if (run.PlannedDeparture.HasValue)
            run.DepartureDelay = delays.NextDepartureDelay(delay, run.PlannedDeparture.Value - run.PlannedArrival.Value);
    }

    private static void AssignDelays(TrainRun run, DelayModel delays)
    {
        if (run.PlannedArrival.HasValue)
        {
            run.ArrivalDelay = delays.NextArrivalDelay();

            if (run.PlannedDeparture.HasValue)
            {
                var stay = run.PlannedDeparture.Value - run.PlannedArrival.Value;
                run.DepartureDelay = delays.NextDepartureDelay(run.ArrivalDelay, stay);
            }

            return;
        }

        // Východzí vlak nemá príchod, meškanie sa mu losuje priamo na odchode.
        run.DepartureDelay = delays.NextArrivalDelay();
    }

    private void AssignDelayReason(TrainRun run, Random random)
    {
        var delay = run.PlannedArrival.HasValue ? run.ArrivalDelay : run.DepartureDelay;

        if (_options.DelayReasons.Count == 0 || delay < _options.MinDelayForReason)
            return;

        if (random.NextDouble() >= _options.DelayReasonProbability)
            return;

        run.DelayReason = _options.DelayReasons[random.Next(_options.DelayReasons.Count)];
    }

    private void AssignTrack(TrainRun run, Track? timetable, TrackAllocator allocator, Random random)
    {
        RunEvents.UpdateOccupancy(run, _options);

        var planned = GvdData.IsRealTrack(timetable) && TrackAllocator.CanUse(timetable)
            ? timetable
            : null;

        if (planned is not null && !allocator.IsManaged(planned))
        {
            // Koľaj z grafikonu je vylúčená z prideľovania. Grafikon neprepisujeme, len ju neobsadzujeme.
            run.Track = planned;
            run.TrackSource = TrackSource.Timetable;
            return;
        }

        if (planned is null)
        {
            var assigned = allocator.ReserveAny(run.OccupiedFrom, run.OccupiedTo, random);
            run.Track = assigned ?? timetable ?? Track.None;
            run.TrackSource = assigned is null ? TrackSource.Conflict : TrackSource.Assigned;
            return;
        }

        if (random.NextDouble() < _options.TrackChangeProbability)
        {
            var changed = allocator.ReserveAny(run.OccupiedFrom, run.OccupiedTo, random, planned, planned);
            if (changed is not null)
            {
                run.Track = changed;
                run.TrackSource = TrackSource.Changed;
                return;
            }
        }

        if (allocator.TryReserve(planned, run.OccupiedFrom, run.OccupiedTo))
        {
            run.Track = planned;
            run.TrackSource = TrackSource.Timetable;
            return;
        }

        // Koľaj z grafikonu je obsadená - vlak musí ísť inam.
        var replacement = allocator.ReserveAny(run.OccupiedFrom, run.OccupiedTo, random, planned, planned);

        run.Track = replacement ?? planned;
        run.TrackSource = replacement is null ? TrackSource.Conflict : TrackSource.Changed;
    }
}
