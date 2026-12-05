using GTNSimulator.Headless;
using GTNSimulator.Mcp;
using GTNSimulator.Properties;
using GTNSimulator.Tools;
using GTNSimulator.XML;
using ToolsCore;
using Utils = ToolsCore.Tools.Utils;

namespace GTNSimulator;

internal static class Program
{
    /// <summary>
    ///     Vstupný bod aplikácie - nastavenia programu a argumenty príkazového riadka sa načítajú tu a hlavné okno
    ///     ich dostane v konštruktore.
    /// </summary>
    /// <param name="args">Argumenty príkazového riadka - viď <see cref="CommandLine" />, pri behu bez okna
    ///     <see cref="HeadlessArgs" />.</param>
    /// <returns>Návratový kód - okno vždy 0, beh bez okna viď <see cref="Headless.Report.RegressionReport.ExitCode" />.</returns>
    [STAThread]
    private static int Main(string[] args)
    {
        // gtnsim.exe je kopia spustaca s konzolou - regresny beh bez okna
        if (HeadlessProgram.IsConsoleHost)
            return HeadlessProgram.Run(args);

        var session = AppInit.Initialization<GTNSimulatorConfig, GTNSimulatorStyle>();
        var commandLine = CommandLine.Parse(args);

        if (commandLine.Help)
        {
            Utils.ShowInfo(Resources.Args_Help);
            return 0;
        }

        using var mcp = new GtnMcpServer();
        AppInit.Run(() => new FMain(session, commandLine, mcp));
        return 0;
    }
}
