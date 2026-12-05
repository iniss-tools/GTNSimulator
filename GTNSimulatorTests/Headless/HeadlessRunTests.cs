using System.Globalization;
using System.Text.Json;
using GTNSimulator.Headless;
using GTNSimulator.Headless.Report;
using GTNSimulator.XML;
using GTNSimulatorTests.Mcp;
using StationSimulator.Contracts.Auth;
using StationSimulator.Contracts.Recordings;

namespace GTNSimulatorTests.Headless;

/// <summary>
///     Regresný beh bez okna nad testovacím grafikonom s falošným INISSom a StationSimulatorom: poradie volaní záznamu,
///     poznámka s parametrami, doplnenie zo základu, výsledok porovnania, návratový kód a zastavenie záznamu pri chybe.
/// </summary>
[TestClass]
public sealed class HeadlessRunTests
{
    private static readonly DateOnly Day = DateOnly.FromDateTime(SimulationFixture.FirstDay);

    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    ///     Úsek 10:10-10:20 s nábehom 5 min - vlak 2005 v ňom vchádza, prichádza a odchádza; pri 600× trvá 1,5 s.
    /// </summary>
    private static string[] Section(int port, params string[] more) =>
    [
        SimulationFixture.TestDataDir, "--day", "2024-01-01", "--from", "10:10", "--until", "10:20", "--speed", "600", "--warmup", "5",
        "--settle", "0", "--port", port.ToString(CultureInfo.InvariantCulture), .. more
    ];

    private static GTNSimulatorConfig Config()
    {
        var config = new GTNSimulatorConfig();
        config.Connection.WatchGtnLog = false;
        // bez meskania a zmeny kolaje - udalosti vlaku su v useku urcite
        config.Simulation.OnTimePercent = 100;
        config.Simulation.TrackChangePercent = 0;
        return config;
    }

    private async Task<(RegressionReport Report, string Output)> RunAsync(FakeStationSimulator simulator, string[] args,
        CancellationToken? cancel = null)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var run = new HeadlessRun(Config(), output, output, (_, _) => simulator) { ProgressInterval = TimeSpan.FromHours(1) };
        var report = await run.RunAsync(HeadlessArgs.Parse(args), cancel ?? TestContext.CancellationToken);
        return (report, output.ToString());
    }

    [TestMethod]
    public async Task Beh_BezZakladu_NahraNovyZaklad()
    {
        using var iniss = new FakeIniss();
        var simulator = new FakeStationSimulator();

        var (report, output) = await RunAsync(simulator, Section(iniss.Port));

        Assert.AreEqual(RegressionResult.Recorded, report.Result, output);
        Assert.AreEqual(0, report.ExitCode);
        Assert.AreEqual("rec-new", report.Recording);
        CollectionAssert.AreEqual(new[] { "me", "list", "start", "stop" }, simulator.Calls);

        var note = RunNote.TryParse(simulator.StartedNote);
        Assert.IsNotNull(note, simulator.StartedNote);
        Assert.AreEqual(Day, note.Day);
        Assert.AreEqual(new TimeOnly(10, 10), note.From);
        Assert.AreEqual(new TimeOnly(10, 20), note.Until);
        Assert.AreEqual(600, note.Speed);
        Assert.AreEqual(5, note.Warmup);
        Assert.AreEqual(Path.GetFullPath(SimulationFixture.TestDataDir), note.Gvd);
        Assert.IsNull(note.Stations);
        Assert.IsNotNull(note.TimetableHash);
        Assert.IsNotNull(note.PlanHash);

        Assert.IsGreaterThan(0, report.Sent);
        Assert.IsTrue(iniss.WaitFor(report.Sent, TimeSpan.FromSeconds(5)), $"INISS dostal {iniss.Lines.Count} z {report.Sent} správ");
    }

    [TestMethod]
    public async Task Beh_ZakladDoplniChybajuceParametre()
    {
        using var iniss = new FakeIniss();
        var first = new FakeStationSimulator { NewName = "rec-1" };
        await RunAsync(first, Section(iniss.Port));

        var second = new FakeStationSimulator { NewName = "rec-2" };
        second.Items.Add(new RecordingInfoDto("rec-1", 100, DateTimeOffset.Now, 60, [1], 10, first.StartedNote));
        var (report, output) = await RunAsync(second, ["--compare", "rec-1", "--settle", "0", "--port", iniss.Port.ToString(CultureInfo.InvariantCulture)]);

        Assert.AreEqual(RegressionResult.Same, report.Result, output);
        Assert.AreEqual(0, report.ExitCode);
        Assert.AreEqual(("rec-1", "rec-2"), second.Compared);
        Assert.AreEqual(PlanMatch.Same, report.Plan);
        Assert.AreEqual("http://localhost:5470/#/recordings/compare?a=rec-1&b=rec-2", report.CompareUrl);

        Assert.AreEqual(RunNote.TryParse(first.StartedNote), RunNote.TryParse(second.StartedNote));
        Assert.IsFalse(report.Warnings.Any(warning => warning.Contains("->", StringComparison.Ordinal)), string.Join("\n", report.Warnings));
    }

    [TestMethod]
    public async Task Beh_InyParameterAkoZaklad_Upozorni()
    {
        using var iniss = new FakeIniss();
        var first = new FakeStationSimulator { NewName = "rec-1" };
        await RunAsync(first, Section(iniss.Port));

        var second = new FakeStationSimulator();
        second.Items.Add(new RecordingInfoDto("rec-1", 100, DateTimeOffset.Now, 60, [1], 10, first.StartedNote));
        var (report, output) = await RunAsync(second, [.. Section(iniss.Port, "--compare", "rec-1", "--seed", "77")]);

        Assert.AreEqual(RegressionResult.Same, report.Result, output);
        Assert.IsTrue(report.Warnings.Any(warning => warning.Contains("--seed", StringComparison.Ordinal)), string.Join("\n", report.Warnings));
    }

    [TestMethod]
    public async Task Beh_RozdielneTabule_VratiKodJedna()
    {
        using var iniss = new FakeIniss();
        var simulator = new FakeStationSimulator();
        simulator.Items.Add(new RecordingInfoDto("rec-1", 100, DateTimeOffset.Now, 60, [1], 10, null));

        BoardStateDto State(double time, params string[] rows) => new(time, time, rows);
        simulator.Comparison = new RecordingComparisonDto(FakeStationSimulator.Side("rec-1"), FakeStationSimulator.Side("rec-new"),
        [
            new BoardComparisonDto("1-3", "Odchody", BoardDifference.Different, 2, 3,
            [
                new ComparisonStepDto(ComparisonStepKind.Same, State(0, "Odchody"), State(0, "Odchody")),
                new ComparisonStepDto(ComparisonStepKind.Changed, State(0.5, "Os 2005", "10:17"), State(0.6, "Os 2005", "10:25")),
                new ComparisonStepDto(ComparisonStepKind.Added, null, State(0.7, ""))
            ]),
            new BoardComparisonDto("1-4", "Príchody", BoardDifference.Same, 1, 1,
                [new ComparisonStepDto(ComparisonStepKind.Same, State(0, "Príchody"), State(0, "Príchody"))])
        ]);

        var (report, output) = await RunAsync(simulator, Section(iniss.Port, "--compare", "rec-1"));

        Assert.AreEqual(RegressionResult.Different, report.Result, output);
        Assert.AreEqual(1, report.ExitCode);
        Assert.AreEqual(2, report.BoardCount);
        Assert.AreEqual(PlanMatch.Unknown, report.Plan);

        var board = report.Boards.Single();
        Assert.AreEqual("1-3", board.Id);
        Assert.HasCount(2, board.Steps);
        // 10:10 + 0,5 s záznamu × 600 = 10:15
        Assert.AreEqual(new DateTime(2024, 1, 1, 10, 15, 0), board.Steps[0].Before!.Time);
        Assert.AreEqual(new DateTime(2024, 1, 1, 10, 16, 0), board.Steps[0].After!.Time);
        Assert.IsNull(board.Steps[1].Before);
        StringAssert.Contains(output, "Os 2005 | 10:25");
    }

    [TestMethod]
    public async Task Beh_SimulatorNahrava_SkonciChybou()
    {
        using var iniss = new FakeIniss();
        var simulator = new FakeStationSimulator { Recorder = new RecorderStatusDto(true, "rec-x", DateTimeOffset.Now, 5, 5) };

        var (report, _) = await RunAsync(simulator, Section(iniss.Port));

        Assert.AreEqual(RegressionResult.Failed, report.Result);
        Assert.AreEqual(2, report.ExitCode);
        StringAssert.Contains(report.Error, "rec-x");
        CollectionAssert.AreEqual(new[] { "me", "list" }, simulator.Calls);
    }

    [TestMethod]
    public async Task Beh_KlucBezOpravnenia_SkonciChybou()
    {
        using var iniss = new FakeIniss();
        var simulator = new FakeStationSimulator
        {
            Me = new MeDto(true, false, true, "gtn", "GTN", "viewer", null, ["simulator.view"])
        };

        var (report, _) = await RunAsync(simulator, Section(iniss.Port));

        Assert.AreEqual(RegressionResult.Failed, report.Result);
        StringAssert.Contains(report.Error, "recordings.manage");
        CollectionAssert.AreEqual(new[] { "me" }, simulator.Calls);
    }

    [TestMethod]
    public async Task Beh_ZakladChyba_SkonciChybou()
    {
        using var iniss = new FakeIniss();
        var simulator = new FakeStationSimulator();

        var (report, _) = await RunAsync(simulator, Section(iniss.Port, "--compare", "rec-0"));

        Assert.AreEqual(RegressionResult.Failed, report.Result);
        StringAssert.Contains(report.Error, "rec-0");
        Assert.DoesNotContain("start", simulator.Calls);
    }

    [TestMethod]
    public async Task Beh_InissNebezi_SkonciPredZaznamom()
    {
        var simulator = new FakeStationSimulator();

        var (report, _) = await RunAsync(simulator, Section(GtnMcpServerTests.FreePort()));

        Assert.AreEqual(RegressionResult.Failed, report.Result);
        CollectionAssert.AreEqual(new[] { "me", "list" }, simulator.Calls);
    }

    [TestMethod]
    public async Task Beh_Prerusenie_ZastaviZaznam()
    {
        using var iniss = new FakeIniss();
        using var cancel = new CancellationTokenSource();
        var simulator = new FakeStationSimulator { OnStart = cancel.Cancel };

        var (report, _) = await RunAsync(simulator, Section(iniss.Port), cancel.Token);

        Assert.AreEqual(RegressionResult.Failed, report.Result);
        Assert.AreEqual(2, report.ExitCode);
        CollectionAssert.AreEqual(new[] { "me", "list", "start", "stop" }, simulator.Calls);
    }

    [TestMethod]
    public async Task Beh_PrepinacOkna_SkonciChybou()
    {
        var simulator = new FakeStationSimulator();

        var (report, _) = await RunAsync(simulator, [SimulationFixture.TestDataDir, "--start"]);

        Assert.AreEqual(RegressionResult.Failed, report.Result);
        StringAssert.Contains(report.Error, "--start");
        Assert.IsEmpty(simulator.Calls);
    }

    [TestMethod]
    public async Task Beh_Report_ZapiseJson()
    {
        using var iniss = new FakeIniss();
        var path = Path.Combine(TestContext.TestRunDirectory ?? Path.GetTempPath(), $"regres-{Guid.NewGuid():N}.json");

        try
        {
            var (report, output) = await RunAsync(new FakeStationSimulator(), Section(iniss.Port, "--report", path));

            Assert.AreEqual(RegressionResult.Recorded, report.Result, output);
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(path, TestContext.CancellationToken));
            Assert.AreEqual("recorded", json.RootElement.GetProperty("result").GetString());
            Assert.AreEqual(0, json.RootElement.GetProperty("exitCode").GetInt32());
            Assert.AreEqual("rec-new", json.RootElement.GetProperty("recording").GetString());
            Assert.AreEqual("2024-01-01", json.RootElement.GetProperty("parameters").GetProperty("day").GetString());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
