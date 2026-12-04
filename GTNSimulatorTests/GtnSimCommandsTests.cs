using System.Globalization;
using GTNSimulator.XML;
using ToolsCore.Commands;

namespace GTNSimulatorTests;

/// <summary>
///     Príkazy hlavného okna pre nastavenia klávesových skratiek.
/// </summary>
[TestClass]
public class GtnSimCommandsTests
{
    [TestMethod]
    [DataRow("sk")]
    [DataRow("cs")]
    public void All_TextyVJazykuProgramuNieIdentifikatory(string culture)
    {
        // strom skratiek bez hlavneho okna (snimky dokumentacie) ukazuje texty z katalogu
        var old = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var commands = All();
            Assert.IsNotEmpty(commands);
            foreach (var command in commands)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(command.Text), command.Id);
                Assert.AreNotEqual(command.Id, command.Text);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = old;
        }
    }

    [TestMethod]
    public void All_IdentifikatoryBezDuplicit()
    {
        var ids = All().Select(command => command.Id).ToList();

        CollectionAssert.IsSubsetOf(new[] { "InfoApp", "CheckUpdates", "ShowLogs", "ReportBug", "SuggestFeature", "Exit" }, ids);
        Assert.HasCount(ids.Count, ids.Distinct().ToList());
    }

    // katalog je internal - test ho cita reflexiou ako DockingFormTests okno
    private static IReadOnlyList<CommandInfo> All() =>
        (IReadOnlyList<CommandInfo>)typeof(GTNSimulatorConfig).Assembly.GetType("GTNSimulator.GtnSimCommands", true)!
            .GetProperty("All")!.GetValue(null)!;
}
