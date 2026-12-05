using System.Globalization;
using GVDEditor.Domain.Entities;
using GTNSimulator.Data;
using GTNSimulator.Gtn;
using GTNSimulator.Simulation;
using ToolsCore.Iniss.Tools;

namespace GTNSimulatorTests;

/// <summary>
///     Testy simulácie viacerých staníc servera INISS2 nad grafikonom <see cref="MultiStationFixture" /> s tromi stanicami za sebou:
///     Lipovec (A), Horany (B) a Javorina (C). Vlak 1001 ide A 8:00 → B 8:20/8:22 → C 8:40, vlak 2002 opačne
///     C 10:00 → B 10:15/10:16 → A 10:30, vlak 3003 z B 8:00 do C 8:15, nočný vlak 9009 A 23:50 → B 0:10/0:12 → C 0:30
///     a autobus 6006 z A do B.
/// </summary>
[TestClass]
public class MultiStationTests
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

    private GvdStations Read(params string[] stations) => _fixture.Read(stations);

    private GvdStations ReadAll() => _fixture.ReadAll();

    /// <summary>
    ///     Všetky vlaky načas, meškanie sa nemení.
    /// </summary>
    private static SimulationOptions OnTime() => new()
    {
        OnTimeProbability = 1.0,
        DelayGrowthProbability = 0.0,
        DelayRecoveryProbability = 0.0,
        TrackChangeProbability = 0.0
    };

    /// <summary>
    ///     Každý vlak mešká, na trati aj v stanici sa meškanie mení.
    /// </summary>
    private static SimulationOptions Delayed(int seed = 1) => new()
    {
        Seed = seed,
        OnTimeProbability = 0.0,
        MeanDelayMinutes = 20,
        DelayGrowthProbability = 0.5,
        DelayRecoveryProbability = 0.5,
        MaxDelayGrowthMinutes = 6
    };

    private static TrainRun Run(IEnumerable<TrainRun> runs, string number, int station) =>
        runs.Single(run => run.Train.Number == number && run.Station.StationId == station);

    private static TimeSpan Minutes(int minutes) => TimeSpan.FromMinutes(minutes);

    [TestMethod]
    public void Plan_LinksStationsOfOneJourney()
    {
        var runs = new DayPlanner(ReadAll(), OnTime()).Plan(Monday);
        var (a, b, c) = (Run(runs, "1001", A), Run(runs, "1001", B), Run(runs, "1001", C));

        Assert.IsNull(a.Previous);
        Assert.AreSame(b, a.Next);
        Assert.AreSame(a, b.Previous);
        Assert.AreSame(c, b.Next);
        Assert.IsNull(c.Next);
        Assert.AreSame(Run(runs, "2002", B), Run(runs, "2002", C).Next, "opacny smer ide od stanice C");
    }

    [TestMethod]
    public void Plan_RunsAreOrderedByTimeAndStation()
    {
        var runs = new DayPlanner(ReadAll(), OnTime()).Plan(Monday);

        // 1001 v A a 3003 v B odchadzaju v rovnakom case - prednost ma skorsia stanica zoznamu
        Assert.AreEqual(("1001", A), (runs[0].Train.Number, runs[0].Station.StationId));
        Assert.AreEqual(("3003", B), (runs[1].Train.Number, runs[1].Station.StationId));
        CollectionAssert.AreEqual(runs.OrderBy(run => run.FirstPlanned).ToList(), runs.ToList());
    }

    [TestMethod]
    public void Plan_DelayCarriesOverToNextStation()
    {
        var options = Delayed();
        options.DelayGrowthProbability = 0.0;
        options.DelayRecoveryProbability = 0.0;

        var runs = new DayPlanner(ReadAll(), options).Plan(Monday);
        var (a, b, c) = (Run(runs, "1001", A), Run(runs, "1001", B), Run(runs, "1001", C));

        Assert.AreNotEqual(TimeSpan.Zero, a.DepartureDelay);
        Assert.AreEqual(a.DepartureDelay, b.ArrivalDelay);
        Assert.AreEqual(b.ArrivalDelay, b.DepartureDelay);
        Assert.AreEqual(b.DepartureDelay, c.ArrivalDelay);
    }

    [TestMethod]
    public void Plan_NeverArrivesBeforeLeavingPreviousStation()
    {
        for (var seed = 1; seed <= 200; seed++)
        {
            foreach (var run in new DayPlanner(ReadAll(), Delayed(seed)).Plan(Monday).Where(run => run.Previous is not null))
            {
                var first = run.ActualArrival ?? run.ActualDeparture;
                Assert.IsGreaterThanOrEqualTo(run.Previous!.LastActual, first!.Value, $"seed {seed}, vlak {run.Train.Number}");
            }
        }
    }

    [TestMethod]
    public void Plan_SameSeedGivesSamePlan()
    {
        var first = new DayPlanner(ReadAll(), Delayed(7)).Plan(Monday);
        var second = new DayPlanner(ReadAll(), Delayed(7)).Plan(Monday);

        CollectionAssert.AreEqual(
            first.Select(run => (run.Train.Number, run.Station.StationId, run.ArrivalDelay, run.DepartureDelay, run.Track.Key)).ToList(),
            second.Select(run => (run.Train.Number, run.Station.StationId, run.ArrivalDelay, run.DepartureDelay, run.Track.Key)).ToList());
    }

    [TestMethod]
    public void Plan_AddingStationKeepsDelaysOfOtherTrains()
    {
        var withoutA = new DayPlanner(Read("02 Horany", "03 Javorina"), Delayed(3)).Plan(Monday);
        var withA = new DayPlanner(ReadAll(), Delayed(3)).Plan(Monday);

        // 2002 ide z C cez B do A - stanica A je az za nimi, meskanie v C a B ostava
        foreach (var station in new[] { C, B })
        {
            var (before, after) = (Run(withoutA, "2002", station), Run(withA, "2002", station));
            Assert.AreEqual((before.ArrivalDelay, before.DepartureDelay), (after.ArrivalDelay, after.DepartureDelay));
        }
    }

    [TestMethod]
    public void Plan_OneStationPerTrainDrawsLikeFirstStationOfJourney()
    {
        var perTrain = Delayed(3);
        perTrain.PerTrainRandom = true;

        var alone = new DayPlanner(Read("01 Lipovec"), perTrain).Plan(Monday);
        var all = new DayPlanner(ReadAll(), Delayed(3)).Plan(Monday);

        // 1001 vychadza z A - seed jazdy je rovnaky, ci sa A simuluje sama alebo s dalsimi
        Assert.AreEqual(Run(all, "1001", A).DepartureDelay, Run(alone, "1001", A).DepartureDelay);
    }

    [TestMethod]
    public void Plan_NightTrainBelongsToBothDays()
    {
        var stations = ReadAll();
        var monday = new DayPlanner(stations, Delayed(5)).Plan(Monday);
        var tuesday = new DayPlanner(stations, Delayed(5)).Plan(Monday.AddDays(1));

        Assert.HasCount(3, monday.Where(run => run.Train.Number == "9009"));
        Assert.HasCount(6, tuesday.Where(run => run.Train.Number == "9009"), "pondelkova jazda aj utorkova");

        var mondayInB = monday.Single(run => run.Train.Number == "9009" && run.Station.StationId == B);
        var sameInTuesday = tuesday.Single(run => run.Train.Number == "9009" && run.Station.StationId == B && run.StationDay == Monday.AddDays(1));

        Assert.AreEqual(Monday.AddDays(1), mondayInB.StationDay);
        Assert.AreEqual(new DateTime(2030, 1, 8, 0, 10, 0), mondayInB.PlannedArrival);
        Assert.AreEqual((mondayInB.ArrivalDelay, mondayInB.DepartureDelay), (sameInTuesday.ArrivalDelay, sameInTuesday.DepartureDelay));
        Assert.AreEqual(Monday, sameInTuesday.Previous?.StationDay, "odchod z A patri pondelku");
    }

    [TestMethod]
    public void Plan_SkipsBusesInTheirStations()
    {
        var planner = new DayPlanner(ReadAll(), OnTime());
        var runs = planner.Plan(Monday);

        Assert.IsFalse(runs.Any(run => run.Train.Number == "6006"));
        CollectionAssert.AreEquivalent(new[] { A, B }, planner.SkippedBuses.Select(skipped => skipped.Station.StationId).ToList());
    }

    [TestMethod]
    public void Plan_ExcludedTracksArePerStation()
    {
        var options = OnTime();
        options.StationExcludedTrackKeys[B] = new HashSet<string> { "1" };

        var runs = new DayPlanner(ReadAll(), options).Plan(Monday);

        Assert.IsTrue(runs.Where(run => run.Station.StationId == B).All(run => run.Track.Key == "2"));
        Assert.IsTrue(runs.Any(run => run.Station.StationId != B && run.Track.Key == "1"));
    }

    [TestMethod]
    public void Messages_CarryStationOfTheirRun()
    {
        using var engine = new SimulationEngine(ReadAll(), OnTime());
        engine.PlanDay(Monday);

        foreach (var station in new[] { A, B, C })
        {
            var run = Run(engine.Runs!, "1001", station);
            Assert.AreEqual(StationCodec.Encode(station), engine.Messages.Build(run.Events[0]).StationField);
        }
    }

    [TestMethod]
    public void Conflicts_OnlyWithinOneStation()
    {
        var runs = new DayPlanner(ReadAll(), OnTime()).Plan(Monday);
        var (inA, inB) = (Run(runs, "1001", A), Run(runs, "3003", B));
        var context = new PlanEditContext(OnTime(), Monday);

        PlanEditing.SetTrack(inA, inA.Station.Tracks.Single(track => track.Key == "1"), context);
        PlanEditing.SetTrack(inB, inB.Station.Tracks.Single(track => track.Key == "1"), context);

        Assert.IsTrue(inA.OccupiedFrom < inB.OccupiedTo && inB.OccupiedFrom < inA.OccupiedTo, "drzia kolaj 1 v rovnakom case");
        Assert.IsEmpty(PlanConflicts.All(runs));
    }

    [TestMethod]
    public void Edit_DelayPropagatesToNextStations()
    {
        using var engine = new SimulationEngine(ReadAll(), OnTime());
        engine.PlanDay(Monday);
        var (a, b, c) = (Run(engine.Runs!, "1001", A), Run(engine.Runs!, "1001", B), Run(engine.Runs!, "1001", C));

        Assert.AreEqual(PlanEditError.None, engine.Edit(a, (run, context) => PlanEditing.SetDepartureDelay(run, Minutes(10), context)));

        Assert.AreEqual((Minutes(10), Minutes(10)), (b.ArrivalDelay, b.DepartureDelay));
        Assert.AreEqual(Minutes(10), c.ArrivalDelay);
        Assert.IsTrue(b.IsChanged);
        Assert.AreEqual(new DateTime(2030, 1, 7, 8, 30, 0), b.Events.Single(simEvent => simEvent.Kind == SimEventKind.Arrival).Time);
    }

    [TestMethod]
    public void Edit_RevertTakesPropagatedDelayBack()
    {
        using var engine = new SimulationEngine(ReadAll(), OnTime());
        engine.PlanDay(Monday);
        var (a, b) = (Run(engine.Runs!, "1001", A), Run(engine.Runs!, "1001", B));

        engine.Edit(a, (run, context) => PlanEditing.SetDepartureDelay(run, Minutes(10), context));
        engine.Edit(a, PlanEditing.Revert);

        Assert.AreEqual(TimeSpan.Zero, b.ArrivalDelay);
        Assert.IsFalse(b.IsChanged);
    }

    [TestMethod]
    public void Edit_DelayOfSeveralStationsIsAddedOnce()
    {
        using var engine = new SimulationEngine(ReadAll(), OnTime());
        engine.PlanDay(Monday);
        var (a, b, c) = (Run(engine.Runs!, "1001", A), Run(engine.Runs!, "1001", B), Run(engine.Runs!, "1001", C));

        var failed = engine.Edit([b, a], (run, context) => PlanEditing.AddDelay(run, Minutes(5), context));

        Assert.IsEmpty(failed);
        Assert.AreEqual(Minutes(5), a.DepartureDelay);
        Assert.AreEqual(Minutes(5), b.ArrivalDelay);
        Assert.AreEqual(Minutes(5), c.ArrivalDelay);
    }

    [TestMethod]
    public void Edit_DoesNotPropagateToPreviousStation()
    {
        using var engine = new SimulationEngine(ReadAll(), OnTime());
        engine.PlanDay(Monday);
        var (a, b) = (Run(engine.Runs!, "1001", A), Run(engine.Runs!, "1001", B));

        engine.Edit(b, (run, context) => PlanEditing.SetArrivalDelay(run, Minutes(15), context));

        Assert.AreEqual(TimeSpan.Zero, a.DepartureDelay);
    }

    [TestMethod]
    public void Edit_ArrivalBeforeLeavingPreviousIsRejected()
    {
        using var engine = new SimulationEngine(ReadAll(), OnTime());
        engine.PlanDay(Monday);
        var b = Run(engine.Runs!, "1001", B);

        // z A odchadza 8:00, do B by prisiel 7:55
        var error = engine.Edit(b, (run, context) => PlanEditing.SetArrivalDelay(run, Minutes(-25), context));

        Assert.AreEqual(PlanEditError.BeforePrevious, error);
        Assert.AreEqual(TimeSpan.Zero, b.ArrivalDelay);
        Assert.AreEqual(PlanEditError.None, engine.Edit(b, (run, context) => PlanEditing.SetArrivalDelay(run, Minutes(-20), context)));
    }

    [TestMethod]
    public void Edit_RevertKeepsTrainAfterPreviousDeparture()
    {
        using var engine = new SimulationEngine(ReadAll(), OnTime());
        engine.PlanDay(Monday);
        var (a, b) = (Run(engine.Runs!, "1001", A), Run(engine.Runs!, "1001", B));
        var context = new PlanEditContext(OnTime(), Monday);

        // meskanie v A bez prenosu (priamo, nie cez engine) - B by sa vratilo pred odchod z A
        PlanEditing.SetDepartureDelay(a, Minutes(30), context);
        PlanEditing.Revert(b, context);

        Assert.AreEqual(Minutes(10), b.ArrivalDelay);
    }

    [TestMethod]
    public void LineDelay_RecoversAtMostReserveOfTravel()
    {
        var options = new SimulationOptions { DelayRecoveryProbability = 1.0, DelayGrowthProbability = 0.0 };
        var delays = new DelayModel(options, new Random(1));

        Assert.AreEqual(Minutes(7), delays.NextLineDelay(Minutes(10), Minutes(30)));
        Assert.AreEqual(TimeSpan.Zero, delays.NextLineDelay(Minutes(2), Minutes(30)));
        Assert.AreEqual(Minutes(10), delays.NextLineDelay(Minutes(10), Minutes(5)), "kratka jazda nema rezervu");
    }

    [TestMethod]
    public void LineDelay_GrowsLikeDuringStay()
    {
        var options = new SimulationOptions { DelayRecoveryProbability = 0.0, DelayGrowthProbability = 1.0, MaxDelayGrowthMinutes = 1 };
        var delays = new DelayModel(options, new Random(1));

        Assert.AreEqual(Minutes(11), delays.NextLineDelay(Minutes(10), Minutes(30)));
    }

    [TestMethod]
    public void TrackClosure_IgnoresTrainsOfOtherStations()
    {
        var runs = new DayPlanner(ReadAll(), OnTime()).Plan(Monday);
        var (inA, inB) = (Run(runs, "1001", A), Run(runs, "3003", B));
        var context = new PlanEditContext(OnTime(), Monday);
        Track TrackIn(TrainRun run, string key) => run.Station.Tracks.Single(track => track.Key == key);

        PlanEditing.SetTrack(inA, TrackIn(inA, "1"), context);
        PlanEditing.SetTrack(inB, TrackIn(inB, "2"), context);

        Assert.AreEqual(PlanEditError.None, TrackClosure.MoveOff(inA, runs, [TrackIn(inA, "2")], context));
        Assert.AreEqual("2", inA.Track.Key);
    }
}
