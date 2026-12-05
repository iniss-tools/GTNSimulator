using GTNSimulator.Data;
using ToolsCore.Iniss2.Grafikon;

namespace GTNSimulatorTests;

/// <summary>
///     Testy výberu staníc INISS2 z príkazového riadka a zo scenára.
/// </summary>
[TestClass]
public class StationSelectorTests
{
    private static readonly Iniss2Station[] Stations =
    [
        new("2030", "01 Lipovec", @"C:\Server\Data\2030\01 Lipovec", 5400010),
        new("2030", "02 Horany", @"C:\Server\Data\2030\02 Horany", 5400015, DirListItemFlags.Stop),
        new("2030", "03 Javorína", @"C:\Server\Data\2030\03 Javorína", 5400020)
    ];

    private static List<int> Select(StationSelector selector, List<string>? missing = null) =>
        selector.Select(Stations, missing ?? []).Select(station => station.Number).ToList();

    [TestMethod]
    public void Select_All_SkipsStops() =>
        CollectionAssert.AreEqual(new[] { 5400010, 5400020 }, Select(StationSelector.Of(["ALL"])));

    [TestMethod]
    public void Select_AllWithNamedStop_AddsTheStop() =>
        CollectionAssert.AreEqual(new[] { 5400010, 5400015, 5400020 }, Select(StationSelector.Of(["all", "02 horany"])));

    [TestMethod]
    public void Select_ByNumberOrName_IgnoresCaseAndDiacriticsAndKeepsOrderOfList() =>
        CollectionAssert.AreEqual(new[] { 5400010, 5400020 }, Select(StationSelector.Of(["03 JAVORINA", "5400010"])));

    [TestMethod]
    public void Select_Missing_IsReported()
    {
        var missing = new List<string>();

        var selected = Select(StationSelector.Of(["5400099", "Nikde", " 01 Lipovec ", ""]), missing);

        CollectionAssert.AreEqual(new[] { 5400010 }, selected);
        CollectionAssert.AreEqual(new[] { "5400099", "Nikde" }, missing);
    }

    [TestMethod]
    public void Of_StationIds_SelectsThemWithStops() =>
        CollectionAssert.AreEqual(new[] { 5400015, 5400020 }, Select(StationSelector.Of([5400020, 5400015])));
}
