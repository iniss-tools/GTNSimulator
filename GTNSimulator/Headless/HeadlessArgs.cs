using GTNSimulator.Net;
using GTNSimulator.Properties;
using GTNSimulator.Tools;

namespace GTNSimulator.Headless;

/// <summary>
///     Argumenty regresného behu bez okna: spoločné s oknom programu (<see cref="CommandLine" /> - grafikon, scenár,
///     stanice, deň, čas od a do, rýchlosť, seed, INISS) a vlastné <c>--record</c> (adresa StationSimulatora),
///     <c>--compare</c> (základný záznam), <c>--warmup</c> (nábeh v minútach), <c>--settle</c> (dobeh v sekundách)
///     a <c>--report</c> (súbor výsledku). Prepínače, ktoré patria len oknu, sú chyba.
/// </summary>
public sealed class HeadlessArgs
{
    /// <summary>
    ///     Najdlhší nábeh pred záznamom [min].
    /// </summary>
    public const int MaxWarmup = 240;

    /// <summary>
    ///     Najdlhší dobeh po konci úseku [s].
    /// </summary>
    public const int MaxSettle = 600;

    private readonly List<string> _errors = [];

    private HeadlessArgs(CommandLine common) => Common = common;

    /// <summary>
    ///     Argumenty spoločné s oknom programu.
    /// </summary>
    public CommandLine Common { get; }

    /// <summary>
    ///     Webová adresa StationSimulatora namiesto adresy z nastavení.
    /// </summary>
    public Uri? Record { get; private set; }

    /// <summary>
    ///     Názov základného záznamu, s ktorým sa nový záznam porovná.
    /// </summary>
    public string? Compare { get; private set; }

    /// <summary>
    ///     Ako dlho simulácia beží pred začiatkom záznamu [min].
    /// </summary>
    public int? Warmup { get; private set; }

    /// <summary>
    ///     Ako dlho sa po konci úseku čaká, kým INISS dopíše tabule [s].
    /// </summary>
    public int? Settle { get; private set; }

    /// <summary>
    ///     Súbor, do ktorého sa zapíše výsledok - <c>.json</c> ako JSON, inak text.
    /// </summary>
    public string? Report { get; private set; }

    /// <summary>
    ///     Zobraziť pomoc a skončiť.
    /// </summary>
    public bool Help => Common.Help;

    /// <summary>
    ///     Chybné argumenty s vysvetlením - spoločné aj vlastné.
    /// </summary>
    public IReadOnlyList<string> Errors => [.. Common.Errors, .. _errors];

    /// <summary>
    ///     Rozloží argumenty programu.
    /// </summary>
    /// <param name="args">Argumenty bez názvu programu.</param>
    /// <returns>Rozložené argumenty.</returns>
    public static HeadlessArgs Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var common = new List<string>();
        var own = new List<(string Name, string? Value)>();

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            var separator = arg.IndexOf('=', StringComparison.Ordinal);
            var name = (separator < 0 ? arg : arg[..separator]).ToLowerInvariant();

            if (!arg.StartsWith("--", StringComparison.Ordinal) || !IsOwnOption(name))
            {
                // spolocne argumenty aj s hodnotami rozlozi CommandLine
                common.Add(arg);
                continue;
            }

            if (separator >= 0)
                own.Add((name, arg[(separator + 1)..]));
            else if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                own.Add((name, args[++i]));
            else
                own.Add((name, null));
        }

        var result = new HeadlessArgs(CommandLine.Parse(common));
        foreach (var (name, value) in own)
        {
            if (value is null)
                result.Error(Resources.Args_MissingValue, name);
            else
                result.SetValue(name, value);
        }

        foreach (var (flag, set) in new[]
                 {
                     ("--connect", result.Common.Connect), ("--plan", result.Common.Plan), ("--start", result.Common.Start),
                     ("--now", result.Common.Now)
                 })
        {
            if (set)
                result.Error(Resources.Cli_WindowOnly, flag);
        }

        return result;
    }

    private static bool IsOwnOption(string name) => name is "--record" or "--compare" or "--warmup" or "--settle" or "--report";

    private void SetValue(string name, string value)
    {
        switch (name)
        {
            case "--record" when StationSimulatorClient.ParseUrl(value) is { } url:
                Record = url;
                break;
            case "--compare" when !string.IsNullOrWhiteSpace(value):
                Compare = value.Trim();
                break;
            case "--warmup" when TryNumber(value, 0, MaxWarmup, out var warmup):
                Warmup = warmup;
                break;
            case "--settle" when TryNumber(value, 0, MaxSettle, out var settle):
                Settle = settle;
                break;
            case "--report" when !string.IsNullOrWhiteSpace(value):
                Report = value.Trim();
                break;
            default:
                Error(Resources.Args_BadValue, name, value);
                break;
        }
    }

    private static bool TryNumber(string value, int min, int max, out int number) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number >= min && number <= max;

    private void Error(string format, params object[] args) => _errors.Add(Texts.F(format, args));
}
