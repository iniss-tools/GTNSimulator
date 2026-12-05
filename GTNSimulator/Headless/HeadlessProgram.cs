using System.Diagnostics.CodeAnalysis;
using GTNSimulator.Net;
using GTNSimulator.Properties;
using GTNSimulator.Tools;
using GTNSimulator.XML;
using Serilog;
using ToolsCore;
using ToolsCore.Tools;

namespace GTNSimulator.Headless;

/// <summary>
///     Beh bez okna cez <c>gtnsim.exe</c> - kópiu spúšťača s konzolou (<c>ConsoleHost.targets</c>). Nastavenia a logy sú
///     spoločné s oknom programu, nastavenia sa len čítajú. Ctrl+C beh preruší a záznam zastaví, druhé Ctrl+C program
///     ukončí hneď.
/// </summary>
public static class HeadlessProgram
{
    /// <summary>
    ///     Názov spúšťača s konzolou.
    /// </summary>
    public const string ConsoleHostName = "gtnsim";

    /// <summary>
    ///     Program beží cez spúšťač s konzolou.
    /// </summary>
    public static bool IsConsoleHost =>
        string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), ConsoleHostName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Odohrá regresný beh podľa argumentov.
    /// </summary>
    /// <param name="args">Argumenty - viď <see cref="HeadlessArgs" />.</param>
    /// <returns>Návratový kód: 0 bez rozdielov alebo nový základ, 1 rozdiely, 2 chyba.</returns>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types",
        Justification = "Neocakavana chyba sa zaloguje a skript dostane kod chyby namiesto padu procesu.")]
    public static int Run(string[] args)
    {
        var config = AppInit.ConsoleInitialization<GTNSimulatorConfig>();
        using var cancel = new CancellationTokenSource();

        void OnCancel(object? sender, ConsoleCancelEventArgs e)
        {
            // prve Ctrl+C zastavi zaznam a skonci, druhe proces hned
            if (cancel.IsCancellationRequested)
                return;

            e.Cancel = true;
            cancel.Cancel();
        }

        Console.CancelKeyPress += OnCancel;
        try
        {
            var parsed = HeadlessArgs.Parse(args);
            if (parsed.Help)
            {
                Console.Out.WriteLine(Resources.Cli_Help);
                return 0;
            }

            var run = new HeadlessRun(config, Console.Out, Console.Error, (url, key) => new StationSimulatorClient(url, key));
            return run.RunAsync(parsed, cancel.Token).GetAwaiter().GetResult().ExitCode;
        }
        catch (Exception e)
        {
            Log.Fatal(e, "Regresny beh spadol");
            Console.Error.WriteLine(Texts.F(Resources.Cli_Failed, e.Message));
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= OnCancel;
            AppLog.Stop();
        }
    }
}
