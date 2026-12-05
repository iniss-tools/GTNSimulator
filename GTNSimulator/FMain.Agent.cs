using GTNSimulator.Data;
using GTNSimulator.Gtn;
using GTNSimulator.Mcp;
using GTNSimulator.Monitor;
using GTNSimulator.Properties;
using GTNSimulator.Simulation;
using GTNSimulator.Tools;
using ModelContextProtocol;
using Serilog;

namespace GTNSimulator;

/// <summary>
///     Hlavné okno ako hostiteľ agenta MCP: to isté ako príkazy okna, len bez dialógov a bez ukladania nastavení.
/// </summary>
internal sealed partial class FMain : ISimulatorHost
{
    /// <summary>
    ///     Dôvod neodoslanej správy v denníku pre agenta (záznam okna má text z prostriedkov).
    /// </summary>
    private const string NotConnected = "Not connected to INISS.";

    private readonly MessageJournal _journal = new();

    /// <summary>
    ///     Server MCP podľa nastavenia programu - pri štarte a po zmene nastavenia; chyba (obsadený port) je v jeho stave
    ///     a v logu, simulátor funguje ďalej.
    /// </summary>
    private async void StartMcp()
    {
        if (_mcp is not null)
            await _mcp.ApplyAsync(new SimulatorAccess(this, this), Config.McpServer);
    }

    /// <summary>
    ///     Simulovaná stanica podľa poľa stanice v správe.
    /// </summary>
    private int? StationOfField(string field) =>
        _stations?.FirstOrDefault(station => StationCodec.Matches(field, station.StationId))?.StationId;

    /// <summary>
    ///     Simulovaná stanica správy, ak sa správa dá prečítať.
    /// </summary>
    private int? StationOfMessage(string text) =>
        GtnEncoder.TryDecode(text, out var message, out _) ? StationOfField(message.StationField) : null;

    GvdStations? ISimulatorHost.Stations => _stations;

    string? ISimulatorHost.GvdDirectory => _gvdDir;

    SimulationEngine? ISimulatorHost.Engine => _engine;

    (bool Connected, string Host, int Port) ISimulatorHost.Connection
    {
        get
        {
            if (_client is { IsConnected: true } client)
                return (true, client.Host, client.Port);

            var (host, port) = ConnectionTarget();
            return (false, host, port);
        }
    }

    bool ISimulatorHost.SendToIniss => _sendToIniss;

    int ISimulatorHost.SentCount => _sentCount;

    string? ISimulatorHost.GtnLogPath => _gtnLog?.Path;

    MessageJournal ISimulatorHost.Journal => _journal;

    IReadOnlyList<DelayReason> ISimulatorHost.DelayReasons => _delayReasons;

    int ISimulatorHost.Speed => SelectedSpeed;

    ISet<string> ISimulatorHost.ExcludedTracks(GvdData station) => ExcludedTracks(station);

    GtnLogEntry? ISimulatorHost.Response(TrainRun run) => _responses.GetValueOrDefault(run);

    void ISimulatorHost.EnsureIdle()
    {
        // otvoreny dialog hlavne okno vypne (CanFocus pozna aj systemove dialogy); rozpisana bunka planu by sa po zmene
        // zapisala do inej jazdy
        if (!CanFocus || !Enabled || UseWaitCursor || dgvPlan.IsCurrentCellInEditMode)
            throw new McpException("simulator.busy: GTNSimulator has a window open or the user is editing the plan; ask the user to finish, then try again.");
    }

    void ISimulatorHost.Report(string text) => AppendLog(LogKind.Info, Texts.F(Resources.Log_Agent, text));

    string? ISimulatorHost.Connect() => Connect();

    void ISimulatorHost.Disconnect() => Disconnect();

    string? ISimulatorHost.OpenGvd(string directory, IReadOnlyList<string>? stations)
    {
        StationSelector? selector;
        try
        {
            selector = AgentStations(directory, stations, out var error);
            if (error is not null)
                return error;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException
                                      or ArgumentException)
        {
            Log.Error(e, "Stanice grafikonu {Directory} sa nepodarilo zistit", directory);
            return e.Message;
        }

        return LoadStations(directory, false, selector, false, out var failed) ? null : failed ?? "The timetable was not loaded.";
    }

    /// <summary>
    ///     Výber staníc grafikonu INISS2 pre agenta - bez dialógu, ktorý by okno ukázalo pri viacerých staniciach.
    /// </summary>
    /// <param name="directory">Otváraný priečinok.</param>
    /// <param name="stations">Stanice od agenta, alebo <see langword="null" /> - naposledy vybrané alebo jediná.</param>
    /// <param name="error">Prečo sa stanice vybrať nedajú.</param>
    /// <returns>Výber pre <see cref="LoadStations(string, bool, StationSelector?, bool, out string?)" />.</returns>
    private StationSelector? AgentStations(string directory, IReadOnlyList<string>? stations, out string? error)
    {
        error = null;
        var station = Iniss2GvdReader.IsStationDir(directory);
        if (station && stations is null)
            return null;

        var found = Iniss2GvdReader.FindStations(station ? GrafikonDir(directory) : directory);
        if (found is null)
        {
            if (stations is not null)
                error = "Stations can be chosen only in an INISS2 timetable.";
            return null;
        }

        if (found.Count == 0)
        {
            error = Texts.F(Resources.Error_Iniss2NoStation, directory);
            return null;
        }

        if (!StationResolver.IsOneGrafikon(found))
        {
            error = "The folder has several timetables: "
                    + string.Join(", ", found.Select(candidate => candidate.Group).Distinct(StringComparer.OrdinalIgnoreCase))
                    + ". Open the folder of one timetable.";
            return null;
        }

        if (stations is null)
        {
            if (found.Count > 1 && RememberedStations(found).Count == 0)
                error = "The timetable has several stations and none were chosen before; pass stations (numbers, folder names or 'all'): "
                        + string.Join(", ", found.Select(candidate => candidate.Number.ToString(CultureInfo.InvariantCulture)
                                                                      + (candidate.IsStop ? " (stop)" : "")))
                        + ".";
            return null;
        }

        var selector = StationSelector.Of(stations);
        var missing = new List<string>();
        if (selector.Select(found, missing).Count == 0 || missing.Count > 0)
        {
            error = missing.Count > 0
                ? "Stations not in the timetable: " + string.Join(", ", missing) + "."
                : "No station was chosen; 'all' leaves out stops.";
            return null;
        }

        return selector;
    }

    SimulationOptions ISimulatorHost.CreateOptions() => ReadOptions();

    string? ISimulatorHost.Plan(DateTime day, DateTime from, SimulationOptions options, Action<IReadOnlyList<TrainRun>, PlanEditContext>? prepare)
    {
        var error = Plan(day, from, options, prepare);
        if (error is not null)
            return error;

        // vyber dna a casu ukazuje naplanovany den
        dtpDay.Value = day;
        dtpFrom.Value = from;
        return null;
    }

    void ISimulatorHost.Start() => StartRun();

    void ISimulatorHost.Pause() => PauseRun();

    void ISimulatorHost.Stop() => StopRun();

    void ISimulatorHost.JumpTo(DateTime time) => JumpRun(time);

    int ISimulatorHost.SetSpeed(int speed)
    {
        UseSpeed(speed);
        return SelectedSpeed;
    }

    string? ISimulatorHost.Send(string text) => SendRaw(text);
}
