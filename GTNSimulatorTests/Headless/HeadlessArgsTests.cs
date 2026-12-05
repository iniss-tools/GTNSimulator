using GTNSimulator.Headless;

namespace GTNSimulatorTests.Headless;

/// <summary>
///     Argumenty behu bez okna: vlastné prepínače s hodnotou za medzerou aj za <c>=</c>, spoločné prepínače cez
///     <c>CommandLine</c> a chyby (prepínač okna, chýbajúca alebo chybná hodnota).
/// </summary>
[TestClass]
public sealed class HeadlessArgsTests
{
    [TestMethod]
    public void Parse_VlastneASpolocnePrepinace()
    {
        var args = HeadlessArgs.Parse([
            @"D:\INISS2\Data\G", "--record", "https://sim:5471", "--compare=rec-1", "--warmup", "15", "--settle=0", "--report", "out.json",
            "--day", "2026-12-05", "--from", "8:00", "--until=9:30", "--station", "1,2", "--speed", "10"
        ]);

        Assert.IsEmpty(args.Errors, string.Join("\n", args.Errors));
        Assert.AreEqual(new Uri("https://sim:5471/"), args.Record);
        Assert.AreEqual("rec-1", args.Compare);
        Assert.AreEqual(15, args.Warmup);
        Assert.AreEqual(0, args.Settle);
        Assert.AreEqual("out.json", args.Report);
        Assert.AreEqual(@"D:\INISS2\Data\G", args.Common.Gvd);
        Assert.AreEqual(new DateOnly(2026, 12, 5), args.Common.Day);
        Assert.AreEqual(new TimeOnly(8, 0), args.Common.From);
        Assert.AreEqual(new TimeOnly(9, 30), args.Common.Until);
        Assert.AreEqual("1,2", args.Common.Stations?.ToString());
        Assert.AreEqual(10, args.Common.Speed);
    }

    [TestMethod]
    public void Parse_BezPrepinacov_NicNezadane()
    {
        var args = HeadlessArgs.Parse([]);

        Assert.IsEmpty(args.Errors);
        Assert.IsNull(args.Record);
        Assert.IsNull(args.Compare);
        Assert.IsNull(args.Warmup);
        Assert.IsNull(args.Settle);
        Assert.IsNull(args.Common.Gvd);
    }

    [TestMethod]
    [DataRow("--connect")]
    [DataRow("--plan")]
    [DataRow("--start")]
    [DataRow("--now")]
    public void Parse_PrepinacOkna_JeChyba(string flag)
    {
        var args = HeadlessArgs.Parse([flag]);

        Assert.HasCount(1, args.Errors);
        StringAssert.Contains(args.Errors[0], flag);
    }

    [TestMethod]
    [DataRow("--record", "ftp://sim")]
    [DataRow("--record", "sim:5470")]
    [DataRow("--warmup", "241")]
    [DataRow("--warmup", "-1")]
    [DataRow("--settle", "601")]
    [DataRow("--compare", " ")]
    public void Parse_ChybnaHodnota_JeChyba(string name, string value)
    {
        var args = HeadlessArgs.Parse([name, value]);

        Assert.HasCount(1, args.Errors);
    }

    [TestMethod]
    public void Parse_ChybajucaHodnota_DalsiPrepinacPlati()
    {
        var args = HeadlessArgs.Parse(["--compare", "--day", "2026-01-02"]);

        Assert.HasCount(1, args.Errors);
        StringAssert.Contains(args.Errors[0], "--compare");
        Assert.IsNull(args.Compare);
        Assert.AreEqual(new DateOnly(2026, 1, 2), args.Common.Day);
    }

    [TestMethod]
    public void Parse_KoniecPredZaciatkom_JeChyba()
    {
        var args = HeadlessArgs.Parse(["--from", "10:00", "--until", "9:00"]);

        Assert.HasCount(1, args.Errors);
        Assert.IsNull(args.Common.Until);
    }

    [TestMethod]
    public void Parse_Help()
    {
        Assert.IsTrue(HeadlessArgs.Parse(["--help"]).Help);
        Assert.IsTrue(HeadlessArgs.Parse(["/?"]).Help);
    }
}
