using GTNSimulator.Headless;

namespace GTNSimulatorTests.Headless;

/// <summary>
///     Poznámka záznamu s parametrami behu: cesta tam a späť, skrátenie na dĺžku, ktorú StationSimulator prijme,
///     a cudzie poznámky.
/// </summary>
[TestClass]
public sealed class RunNoteTests
{
    private static readonly RunNote Note = new()
    {
        Gvd = @"D:\INISS2\Server\Data\GVD 2026\Žilina",
        Stations = [5461360, 5433295],
        Scenario = @"C:\Scenáre\deň.gtn",
        Day = new DateOnly(2026, 12, 5),
        From = new TimeOnly(8, 0),
        Until = new TimeOnly(9, 30, 15),
        Seed = 42,
        Speed = 10,
        Warmup = 30,
        TimetableHash = "0123456789abcdef",
        PlanHash = "fedcba9876543210",
        App = "2.3.0"
    };

    [TestMethod]
    public void Format_TryParse_VratiRovnakeParametre()
    {
        var note = Note.Format("GTNSimulator Žilina");

        Assert.StartsWith("GTNSimulator Žilina " + RunNote.Marker, note);
        var parsed = RunNote.TryParse(note);
        Assert.IsNotNull(parsed);
        Assert.AreEqual(Note.Gvd, parsed.Gvd);
        CollectionAssert.AreEqual(Note.Stations!.ToList(), parsed.Stations!.ToList());
        Assert.AreEqual(Note with { Stations = parsed.Stations }, parsed);
    }

    [TestMethod]
    public void Format_BezKonca_KoniecChyba()
    {
        var parsed = RunNote.TryParse((Note with { Until = null, Stations = null, Scenario = null }).Format("x"));

        Assert.IsNotNull(parsed);
        Assert.IsNull(parsed.Until);
        Assert.IsNull(parsed.Stations);
        Assert.IsNull(parsed.Scenario);
    }

    [TestMethod]
    public void Format_DlhaCesta_VynechaPopisACesty()
    {
        var note = (Note with { Gvd = @"D:\" + new string('a', 450) }).Format("GTNSimulator");

        Assert.IsLessThanOrEqualTo(RunNote.MaxLength, note.Length);
        Assert.StartsWith(RunNote.Marker, note);
        var parsed = RunNote.TryParse(note);
        Assert.IsNotNull(parsed);
        Assert.IsNull(parsed.Gvd);
        Assert.IsNull(parsed.Scenario);
        Assert.AreEqual(Note.Day, parsed.Day);
        Assert.HasCount(2, parsed.Stations!);
    }

    [TestMethod]
    public void Format_PopisSaNezmesti_OstaneJson()
    {
        var note = Note.Format(new string('x', 400));

        Assert.IsLessThanOrEqualTo(RunNote.MaxLength, note.Length);
        Assert.AreEqual(Note.Gvd, RunNote.TryParse(note)?.Gvd);
    }

    [TestMethod]
    public void Format_VelaStanic_VynechaAjStanice()
    {
        var note = (Note with { Stations = Enumerable.Range(5_000_000, 60).ToList() }).Format("x");

        Assert.IsLessThanOrEqualTo(RunNote.MaxLength, note.Length);
        var parsed = RunNote.TryParse(note);
        Assert.IsNotNull(parsed);
        Assert.IsNull(parsed.Stations);
        Assert.AreEqual(Note.PlanHash, parsed.PlanHash);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("ručný záznam pred zmenou skriptu")]
    [DataRow("gtnsim:{nie je json")]
    [DataRow("gtnsim:{\"v\":2,\"day\":\"2026-12-05\"}")]
    public void TryParse_CudziaPoznamka_VratiNull(string? note) => Assert.IsNull(RunNote.TryParse(note));
}
