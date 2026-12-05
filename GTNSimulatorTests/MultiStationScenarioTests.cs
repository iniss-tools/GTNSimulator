using GTNSimulator.Data;
using GTNSimulator.Simulation;

namespace GTNSimulatorTests;

/// <summary>
///     Testy scenára dňa pri viacerých staniciach servera INISS2 nad grafikonom <see cref="MultiStationFixture" /> -
///     stanice a zmeny so stanicou v súbore a ich prenesenie na nový plán.
/// </summary>
[TestClass]
public class MultiStationScenarioTests
{
    private const int A = MultiStationFixture.A;
    private const int B = MultiStationFixture.B;
    private const int C = MultiStationFixture.C;

    private static readonly DateTime Monday = MultiStationFixture.Monday;

    private MultiStationFixture _fixture = null!;

    [TestInitialize]
    public void Init() => _fixture = new MultiStationFixture();

    [TestCleanup]
    public void Cleanup() => _fixture.Delete();

    /// <summary>
    ///     Každý vlak mešká, koľaj sa občas zmení.
    /// </summary>
    private static SimulationOptions Options() => new()
    {
        Seed = 11,
        OnTimeProbability = 0.0,
        MeanDelayMinutes = 10,
        TrackChangeProbability = 0.3
    };

    private static PlanEditContext Context(SimulationOptions options, DateTime day) => new(options, day);

    private static TrainRun Run(IEnumerable<TrainRun> runs, string number, int station) =>
        runs.Single(run => run.Train.Number == number && run.Station.StationId == station);

    private static (TimeSpan, TimeSpan, string, int, bool) Values(TrainRun run) =>
        (run.ArrivalDelay, run.DepartureDelay, run.Track.Key, run.DelayReason, run.Suppressed);

    /// <summary>
    ///     Plán so zmenou meškania v B, koľaje v C a potlačeným vlakom v C - bez prenesenia do ďalších staníc.
    /// </summary>
    private static IReadOnlyList<TrainRun> PlanWithChanges(GvdStations stations, SimulationOptions options)
    {
        var runs = new DayPlanner(stations, options).Plan(Monday);
        var context = Context(options, Monday);

        var late = Run(runs, "1001", B);
        Assert.AreEqual(PlanEditError.None, PlanEditing.SetArrivalDelay(late, late.ArrivalDelay + TimeSpan.FromMinutes(5), context));

        var moved = Run(runs, "2002", C);
        var otherTrack = moved.Station.Tracks.Single(track => track.Key == (moved.Track.Key == "1" ? "2" : "1"));
        Assert.AreEqual(PlanEditError.None, PlanEditing.SetTrack(moved, otherTrack, context));

        Assert.AreEqual(PlanEditError.None, PlanEditing.SetSuppressed(Run(runs, "3003", C), true, context));

        return runs;
    }

    [TestMethod]
    public void Capture_HasStationsAndChangesWithStation()
    {
        var stations = _fixture.ReadAll();
        var options = Options();

        var scenario = DayScenario.Capture(stations, Monday, Monday, options, PlanWithChanges(stations, options));

        Assert.IsNull(scenario.StationId);
        Assert.IsNull(scenario.ExcludedTracks);
        CollectionAssert.AreEqual(new[] { A, B, C }, scenario.StationIds.ToList());
        Assert.HasCount(3, scenario.Changes);

        var change = scenario.Changes.Single(candidate => candidate.Train == "1001");
        Assert.AreEqual(B, change.Station);
        Assert.AreEqual(new DateTime(2030, 1, 7, 8, 20, 0), change.Planned);
    }

    [TestMethod]
    public void Capture_OneStation_KeepsFormatOfOneStation()
    {
        var stations = _fixture.Read("02 Horany");
        var options = Options();
        var runs = new DayPlanner(stations, options).Plan(Monday);
        PlanEditing.SetSuppressed(Run(runs, "1001", B), true, Context(options, Monday));
        var path = Path.Combine(_fixture.DataDir, "jedna" + ScenarioFile.Extension);

        var scenario = DayScenario.Capture(stations, Monday, Monday, options, runs);
        ScenarioFile.Write(path, scenario);

        Assert.AreEqual(B, scenario.StationId);
        Assert.IsNull(scenario.Stations);
        Assert.IsNotNull(scenario.ExcludedTracks);
        var json = File.ReadAllText(path);
        Assert.DoesNotContain("\"stations\"", json);
        Assert.DoesNotContain("\"planned\"", json);
    }

    [TestMethod]
    public void FileRoundTrip_RebuildsTheSameDayInAllStations()
    {
        var options = Options();
        var original = PlanWithChanges(_fixture.ReadAll(), options);
        var path = Path.Combine(_fixture.DataDir, "viac" + ScenarioFile.Extension);

        ScenarioFile.Write(path, DayScenario.Capture(_fixture.ReadAll(), Monday, Monday, options, original));
        var scenario = ScenarioFile.Read(path);
        var replayOptions = scenario.ToOptions([], 1);
        var replay = new DayPlanner(_fixture.ReadAll(), replayOptions).Plan(Monday);

        Assert.IsEmpty(scenario.Apply(replay, Context(replayOptions, Monday)));
        Assert.HasCount(original.Count, replay);
        foreach (var (run, copy) in original.Zip(replay))
        {
            Assert.AreEqual((run.Train.Number, run.Station.StationId, run.FirstPlanned), (copy.Train.Number, copy.Station.StationId, copy.FirstPlanned));
            Assert.AreEqual(Values(run), Values(copy), run.ToString());
        }
    }

    [TestMethod]
    public void Apply_DoesNotPropagateDelay()
    {
        var stations = _fixture.ReadAll();
        var options = Options();
        var runs = new DayPlanner(stations, options).Plan(Monday);
        var a = Run(runs, "1001", A);
        Assert.AreNotEqual(TimeSpan.Zero, a.DepartureDelay);

        // bez SimulationEngine.Edit sa meskanie neprenesie - scenar ma zmenu len v A
        Assert.AreEqual(PlanEditError.None, PlanEditing.SetDepartureDelay(a, TimeSpan.Zero, Context(options, Monday)));
        var scenario = DayScenario.Capture(stations, Monday, Monday, options, runs);
        Assert.AreEqual(A, scenario.Changes.Single().Station);

        var replay = new DayPlanner(stations, options).Plan(Monday);
        Assert.IsEmpty(scenario.Apply(replay, Context(options, Monday)));

        Assert.AreEqual(TimeSpan.Zero, Run(replay, "1001", A).DepartureDelay);
        Assert.IsFalse(Run(replay, "1001", B).IsChanged, "v B ostáva vylosované meškanie");
    }

    [TestMethod]
    public void Apply_NightTrainTwiceInStation_ChangesItsOwnRun()
    {
        var tuesday = Monday.AddDays(1);
        var stations = _fixture.ReadAll();
        var options = Options();
        var runs = new DayPlanner(stations, options).Plan(tuesday);
        List<TrainRun> NightInB(IEnumerable<TrainRun> plan) =>
            plan.Where(run => run.Train.Number == "9009" && run.Station.StationId == B).OrderBy(run => run.FirstPlanned).ToList();

        Assert.HasCount(2, NightInB(runs), "pondelková aj utorková jazda");
        PlanEditing.SetSuppressed(NightInB(runs)[1], true, Context(options, tuesday));
        var scenario = DayScenario.Capture(stations, tuesday, tuesday, options, runs);

        var replay = new DayPlanner(stations, options).Plan(tuesday);
        Assert.IsEmpty(scenario.Apply(replay, Context(options, tuesday)));

        CollectionAssert.AreEqual(new[] { false, true }, NightInB(replay).Select(run => run.Suppressed).ToList());
    }

    [TestMethod]
    public void Apply_ChangeWithoutStation_BelongsToStationOfScenario()
    {
        var options = Options();
        var runs = new DayPlanner(_fixture.ReadAll(), options).Plan(Monday);
        var scenario = new DayScenario { StationId = B, Changes = [new RunChange { Train = "1001", Suppressed = true }] };

        Assert.IsEmpty(scenario.Apply(runs, Context(options, Monday)));

        CollectionAssert.AreEqual(new[] { false, true, false }, new[] { A, B, C }.Select(id => Run(runs, "1001", id).Suppressed).ToList());
    }

    [TestMethod]
    public void Apply_ChangesOfStationsNotSimulated_AreNotFound()
    {
        var options = Options();
        var scenario = DayScenario.Capture(_fixture.ReadAll(), Monday, Monday, options, PlanWithChanges(_fixture.ReadAll(), options));
        var onlyC = new DayPlanner(_fixture.Read("03 Javorina"), options).Plan(Monday);

        var failed = scenario.Apply(onlyC, Context(options, Monday));

        Assert.AreEqual(("1001", B, PlanEditError.NotPending), (failed.Single().Change.Train, failed.Single().Change.Station, failed.Single().Error));
        Assert.IsTrue(Run(onlyC, "3003", C).Suppressed);
    }

    [TestMethod]
    public void ExcludedTracks_ArePerStation()
    {
        var stations = _fixture.ReadAll();
        var options = Options();
        options.StationExcludedTrackKeys[B] = new HashSet<string> { "1" };
        var runs = new DayPlanner(stations, options).Plan(Monday);

        var scenario = DayScenario.Capture(stations, Monday, Monday, options, runs);
        var replayOptions = scenario.ToOptions([], 1);

        CollectionAssert.AreEqual(new[] { "1" }, scenario.ExcludedTracksOf(B)!.ToList());
        Assert.IsEmpty(scenario.ExcludedTracksOf(A)!);
        Assert.IsNull(scenario.ExcludedTracksOf(5400099));
        Assert.Contains("1", replayOptions.ExcludedTracksOf(B));
        Assert.IsEmpty(replayOptions.ExcludedTracksOf(A));
    }
}
