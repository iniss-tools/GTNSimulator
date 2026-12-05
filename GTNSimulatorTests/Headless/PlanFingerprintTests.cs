using GTNSimulator.Headless;
using GTNSimulator.Simulation;

namespace GTNSimulatorTests.Headless;

/// <summary>
///     Odtlačky plánu: rovnaký plán dá rovnaký odtlačok, iné losovanie alebo zmena meškania zmení len odtlačok plánu,
///     iné vlaky aj odtlačok grafikonu.
/// </summary>
[TestClass]
public sealed class PlanFingerprintTests
{
    private static readonly DateTime Day = SimulationFixture.FirstDay;

    private static IReadOnlyList<TrainRun> Plan(int seed) =>
        new DayPlanner(SimulationFixture.Gvd, new SimulationOptions { Seed = seed, PerTrainRandom = true, OnTimeProbability = 0 }).Plan(Day);

    [TestMethod]
    public void RovnakyPlan_RovnakeOdtlacky()
    {
        Assert.AreEqual(PlanFingerprint.Timetable(Plan(1)), PlanFingerprint.Timetable(Plan(1)));
        Assert.AreEqual(PlanFingerprint.Plan(Plan(1)), PlanFingerprint.Plan(Plan(1)));
        Assert.AreEqual(16, PlanFingerprint.Plan(Plan(1)).Length);
    }

    [TestMethod]
    public void PoradieJazd_NemeniOdtlacky()
    {
        var runs = Plan(1);

        Assert.AreEqual(PlanFingerprint.Timetable(runs), PlanFingerprint.Timetable(runs.Reverse()));
        Assert.AreEqual(PlanFingerprint.Plan(runs), PlanFingerprint.Plan(runs.Reverse()));
    }

    [TestMethod]
    public void InySeed_InyPlanRovnakyGrafikon()
    {
        Assert.AreEqual(PlanFingerprint.Timetable(Plan(1)), PlanFingerprint.Timetable(Plan(2)));
        Assert.AreNotEqual(PlanFingerprint.Plan(Plan(1)), PlanFingerprint.Plan(Plan(2)));
    }

    [TestMethod]
    public void ZmenaMeskania_MeniLenPlan()
    {
        var runs = Plan(1);
        var timetable = PlanFingerprint.Timetable(runs);
        var plan = PlanFingerprint.Plan(runs);

        var run = runs.First(candidate => candidate.PlannedDeparture.HasValue);
        var context = new PlanEditContext(new SimulationOptions(), Day);
        Assert.AreEqual(PlanEditError.None, PlanEditing.AddDelay(run, TimeSpan.FromMinutes(7), context));

        Assert.AreEqual(timetable, PlanFingerprint.Timetable(runs));
        Assert.AreNotEqual(plan, PlanFingerprint.Plan(runs));
    }

    [TestMethod]
    public void InyVlak_MeniGrafikon()
    {
        var runs = Plan(1);

        Assert.AreNotEqual(PlanFingerprint.Timetable(runs), PlanFingerprint.Timetable(runs.Skip(1)));
    }
}
