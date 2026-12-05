using GTNSimulator.Data;
using GTNSimulator.Simulation;

namespace GTNSimulatorTests;

/// <summary>
///     Testy losovania po vlakoch (<see cref="SimulationOptions.PerTrainRandom" />) - zmena grafikonu nesmie zmeniť losy
///     ostatných vlakov, inak by regresný test ukázal rozdiely skoro všade.
/// </summary>
[TestClass]
public class PerTrainRandomTests
{
    private static readonly DateTime Day = SimulationFixture.FirstDay;

    private static SimulationOptions Options(bool perTrain, int seed = 11) => new()
    {
        Seed = seed,
        PerTrainRandom = perTrain,
        OnTimeProbability = 0.3,
        TrackChangeProbability = 0.0,
        DelayReasonProbability = 1.0,
        DelayReasons = [1, 2, 3]
    };

    private static Dictionary<string, (TimeSpan, TimeSpan, int)> Draws(IEnumerable<TrainRun> runs) =>
        runs.ToDictionary(run => run.Train.Number, run => (run.ArrivalDelay, run.DepartureDelay, run.DelayReason));

    /// <summary>
    ///     Grafikon bez vlaku, ktorý ide v deň testu ako prvý - zdieľaný <see cref="SimulationFixture.Gvd" /> sa meniť nesmie.
    /// </summary>
    private static GvdData WithoutFirstTrain(out string removed)
    {
        var gvd = GvdLightReader.Read(SimulationFixture.TestDataDir);
        var first = new DayPlanner(gvd, Options(false)).Plan(Day)[0].Train;
        gvd.Trains.RemoveAll(train => train.Number == first.Number);
        removed = first.Number;
        return gvd;
    }

    [TestMethod]
    public void PerTrain_RemovingTrainKeepsDrawsOfOthers()
    {
        var full = Draws(new DayPlanner(SimulationFixture.Gvd, Options(true)).Plan(Day));
        var reduced = Draws(new DayPlanner(WithoutFirstTrain(out var removed), Options(true)).Plan(Day));

        Assert.IsFalse(reduced.ContainsKey(removed));
        Assert.IsGreaterThan(1, reduced.Count);
        foreach (var (number, draws) in reduced)
            Assert.AreEqual(full[number], draws, $"vlak {number}");
    }

    [TestMethod]
    public void OneGenerator_RemovingTrainShiftsDrawsOfOthers()
    {
        // bez volby po vlakoch posunie zruseny vlak losy vsetkych dalsich - preto volba existuje
        var full = Draws(new DayPlanner(SimulationFixture.Gvd, Options(false)).Plan(Day));
        var reduced = Draws(new DayPlanner(WithoutFirstTrain(out _), Options(false)).Plan(Day));

        Assert.IsTrue(reduced.Any(pair => full[pair.Key] != pair.Value));
    }

    [TestMethod]
    public void PerTrain_DependsOnSeed()
    {
        var signatures = Enumerable.Range(1, 10)
            .Select(seed => string.Join(";", new DayPlanner(SimulationFixture.Gvd, Options(true, seed)).Plan(Day).Select(run => run.ArrivalDelay)))
            .ToHashSet();

        Assert.IsGreaterThan(1, signatures.Count);
    }

    [TestMethod]
    public void TrainSeed_IsStableAcrossVersions()
    {
        // zaznamy regresneho testu sa porovnavaju po mesiacoch - seed vlaku sa nesmie zmenit
        Assert.AreEqual(475133135, DayPlanner.TrainSeed(1, "1234", new DateOnly(2026, 12, 5)));
        Assert.AreEqual(203949885, DayPlanner.TrainSeed(42, " 617 ", new DateOnly(2030, 1, 7)));
    }

    [TestMethod]
    public void TrainSeed_DiffersByNumberAndDay()
    {
        var day = new DateOnly(2026, 12, 5);

        Assert.AreNotEqual(DayPlanner.TrainSeed(1, "1234", day), DayPlanner.TrainSeed(1, "1235", day));
        Assert.AreNotEqual(DayPlanner.TrainSeed(1, "1234", day), DayPlanner.TrainSeed(1, "1234", day.AddDays(1)));
        Assert.AreNotEqual(DayPlanner.TrainSeed(1, "1234", day), DayPlanner.TrainSeed(2, "1234", day));
    }

    [TestMethod]
    public void Scenario_KeepsPerTrainRandom()
    {
        var options = Options(true);
        var runs = new DayPlanner(SimulationFixture.Gvd, options).Plan(Day);
        var path = Path.Combine(Path.GetTempPath(), $"gtn-{Guid.NewGuid():N}{ScenarioFile.Extension}");

        try
        {
            ScenarioFile.Write(path, DayScenario.Capture(SimulationFixture.Gvd.StationId, Day, Day, options, runs));
            var scenario = ScenarioFile.Read(path);

            Assert.IsTrue(scenario.PerTrainRandom);
            Assert.IsTrue(scenario.ToOptions([1, 2, 3], 1).PerTrainRandom);
            StringAssert.Contains(File.ReadAllText(path), "\"perTrainRandom\": true");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void Scenario_WithoutOptionStaysOldFormat()
    {
        var options = Options(false);
        var runs = new DayPlanner(SimulationFixture.Gvd, options).Plan(Day);
        var path = Path.Combine(Path.GetTempPath(), $"gtn-{Guid.NewGuid():N}{ScenarioFile.Extension}");

        try
        {
            ScenarioFile.Write(path, DayScenario.Capture(SimulationFixture.Gvd.StationId, Day, Day, options, runs));

            Assert.DoesNotContain("perTrainRandom", File.ReadAllText(path));
            Assert.IsFalse(ScenarioFile.Read(path).PerTrainRandom);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
