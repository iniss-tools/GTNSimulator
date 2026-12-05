using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using GTNSimulator.Data;
using GTNSimulator.Mcp.Results;
using GTNSimulator.Simulation;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace GTNSimulator.Mcp;

/// <summary>
///     Nástroje MCP, ktoré ovládajú simulátor: grafikon, spojenie s INISSom, plánovanie dňa a beh virtuálneho času.
/// </summary>
[McpServerToolType]
internal static class RunTools
{
    private const string DiscardDescription = "Discard manual changes of the current plan; without it a plan with changes is kept and the call fails.";
    private const int MaxWaitSeconds = 120;
    private static readonly TimeSpan WaitPoll = TimeSpan.FromMilliseconds(250);

    [McpServerTool(Name = "open_gvd", Title = "Open timetable", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Opens a timetable in the simulator, or reloads the open one after it was changed (e.g. in GVDEditor or GVXEditor). "
                 + "The current plan is discarded. Folders: INISS 3.39 timetable (DATA\\station.year), INISS2 station, timetable group, "
                 + "data folder or installation.")]
    public static Task<SimulatorStatus> OpenGvd(
        SimulatorAccess simulator,
        [Description("Absolute folder path; empty = reload the open timetable with the same stations.")] string? path = null,
        [Description("INISS2 stations to simulate (numbers or folder names, 'all' = every station); empty = the stations chosen last time or the only one.")]
        string[]? stations = null,
        [Description(DiscardDescription)] bool discardChanges = false) =>
        simulator.WriteAsync(host =>
        {
            EnsureDiscard(host, discardChanges);
            var directory = string.IsNullOrWhiteSpace(path) ? host.GvdDirectory : path.Trim();
            if (directory is null)
                throw new McpException("gvd.path: No timetable is open; give its folder path.");
            if (!Path.IsPathFullyQualified(directory) || !Directory.Exists(directory))
                throw new McpException($"gvd.notFound: Folder '{directory}' does not exist; give an absolute path.");

            // znovu nacitanie bez zadanych stanic ostane pri simulovanych staniciach
            IReadOnlyList<string>? selection = stations is { Length: > 0 } ? stations : null;
            if (selection is null && string.IsNullOrWhiteSpace(path) && host.Stations is { IsIniss2: true } loaded)
                selection = loaded.Select(station => station.StationId.ToString(CultureInfo.InvariantCulture)).ToList();

            if (host.OpenGvd(directory, selection) is { } error)
                throw new McpException("gvd.load: " + error);

            host.Report("open_gvd " + directory);
            return McpViews.Status(host);
        });

    [McpServerTool(Name = "connect", Title = "Connect to INISS", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = true,
        UseStructuredContent = true)]
    [Description("Opens the TCP connection to INISS (host and port from the program settings, INISS2 port from the server). Without "
                 + "a connection due events are not sent.")]
    public static Task<SimulatorStatus> Connect(SimulatorAccess simulator) =>
        simulator.WriteAsync(host =>
        {
            if (!host.Connection.Connected && host.Connect() is { } error)
                throw new McpException("connection.failed: " + error);
            return McpViews.Status(host);
        });

    [McpServerTool(Name = "disconnect", Title = "Disconnect from INISS", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Closes the connection to INISS. The simulation keeps running; due events fail as not sent.")]
    public static Task<SimulatorStatus> Disconnect(SimulatorAccess simulator) =>
        simulator.WriteAsync(host =>
        {
            if (host.Connection.Connected)
                host.Disconnect();
            return McpViews.Status(host);
        });

    [McpServerTool(Name = "plan_day", Title = "Plan a day", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Plans a day of the open timetable: the random model draws delays, tracks and delay reasons of every train run (the same "
                 + "seed, day and settings give the same plan) and the virtual clock is set to 'from'; earlier events are skipped. "
                 + "The simulation is paused - start it with start_simulation. A scenario file (.gtn saved by the user) gives the day, "
                 + "start, seed and manual changes. With until the run pauses by itself at that time - wait for it with wait_for_time.")]
    public static Task<PlanResult> PlanDay(
        SimulatorAccess simulator,
        [Description("Day to simulate; default = today. Ignored with a scenario.")] DateOnly? day = null,
        [Description("Start of the simulation on that day, e.g. 06:00:00; default 00:00:00. Ignored with a scenario.")] TimeOnly? from = null,
        [Description("Seed of the random model; default from the program settings. Ignored with a scenario.")] int? seed = null,
        [Description("Absolute path of a day scenario file (.gtn).")] string? scenario = null,
        [Description("Time of the planned day the run pauses at by itself, e.g. 16:00:00 - the end of a replayed section; default no end. "
                     + "Applies with a scenario too.")] TimeOnly? until = null,
        [Description(DiscardDescription)] bool discardChanges = false) =>
        simulator.WriteAsync(host =>
        {
            var stations = McpGuards.Stations(host);
            EnsureDiscard(host, discardChanges);

            var failures = new List<string>();
            DateTime start;
            SimulationOptions options;
            Action<IReadOnlyList<TrainRun>, PlanEditContext>? prepare = null;
            if (!string.IsNullOrWhiteSpace(scenario))
            {
                var file = ReadScenario(scenario.Trim());
                var ids = file.StationIds;
                if (ids.Count > 0 && !stations.Select(station => station.StationId).ToHashSet().SetEquals(ids))
                    throw new McpException($"scenario.stations: The scenario is for stations {string.Join(", ", ids)}; open them first with open_gvd (stations).");

                start = file.Day.ToDateTime(file.From);
                options = file.ToOptions(stations, host.CreateOptions(), host.ExcludedTracks);
                prepare = (runs, context) => failures.AddRange(file.Apply(runs, context)
                    .Select(item => $"{item.Change.Train}{(item.Change.Station is { } id ? " at " + id.ToString(CultureInfo.InvariantCulture) : "")}: "
                                    + (item.Error == PlanEditError.NotPending ? "the train is not in the plan." : McpText.Describe(item.Error))));
            }
            else
            {
                start = (day ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(from ?? TimeOnly.MinValue);
                options = host.CreateOptions();
                if (seed is { } value)
                    options.Seed = value;
            }

            // koniec sa overi pred naplanovanim - chybny parameter nesmie zahodit doterajsi plan
            DateTime? end = until is { } time ? start.Date + time.ToTimeSpan() : null;
            if (end <= start)
                throw new McpException(string.Create(CultureInfo.InvariantCulture,
                    $"plan.until: until {until:HH:mm:ss} must be after the start {start:HH:mm:ss}."));

            if (host.Plan(start.Date, start, options, prepare) is { } error)
                throw new McpException("plan.failed: " + error);

            McpGuards.Plan(host).Until = end;
            host.Report(string.Create(CultureInfo.InvariantCulture,
                $"plan_day {start:yyyy-MM-dd HH:mm} seed {options.Seed}{(end is { } stop ? $" until {stop:HH:mm:ss}" : "")}"));
            return new PlanResult(McpViews.Plan(McpGuards.Plan(host), host.Speed), failures);
        });

    [McpServerTool(Name = "run_now", Title = "Run in real time", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = true,
        UseStructuredContent = true)]
    [Description("Simulates today from now at speed 1 and starts - only then do message times match the INISS clock, which drives its "
                 + "automatic announcements. A plan of today is kept and moved to now; otherwise today is planned anew.")]
    public static Task<SimulatorStatus> RunNow(
        SimulatorAccess simulator,
        [Description(DiscardDescription)] bool discardChanges = false) =>
        simulator.WriteAsync(host =>
        {
            McpGuards.Stations(host);
            var now = DateTime.Now;
            host.SetSpeed(1);
            if (host.Engine is { Timeline: not null } engine && engine.Day == now.Date)
            {
                if (engine.VirtualTime < now)
                    host.JumpTo(now);
            }
            else
            {
                EnsureDiscard(host, discardChanges);
                if (host.Plan(now.Date, now, host.CreateOptions(), null) is { } error)
                    throw new McpException("plan.failed: " + error);
            }

            host.Start();
            host.Report("run_now");
            return McpViews.Status(host);
        });

    [McpServerTool(Name = "start_simulation", Title = "Start simulation", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = true,
        UseStructuredContent = true)]
    [Description("Starts or resumes the virtual clock; due events are sent to INISS (when connected and sending is on).")]
    public static Task<SimulatorStatus> StartSimulation(SimulatorAccess simulator) =>
        simulator.WriteAsync(host =>
        {
            McpGuards.Plan(host);
            host.Start();
            host.Report("start_simulation");
            return McpViews.Status(host);
        });

    [McpServerTool(Name = "pause_simulation", Title = "Pause simulation", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Pauses the virtual clock where it is.")]
    public static Task<SimulatorStatus> PauseSimulation(SimulatorAccess simulator) =>
        simulator.WriteAsync(host =>
        {
            McpGuards.Plan(host);
            host.Pause();
            host.Report("pause_simulation");
            return McpViews.Status(host);
        });

    [McpServerTool(Name = "stop_simulation", Title = "Stop simulation", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Stops the clock and returns the day to its planned start: all events after it are pending again, changes of the plan stay. "
                 + "INISS keeps what it already received.")]
    public static Task<SimulatorStatus> StopSimulation(SimulatorAccess simulator) =>
        simulator.WriteAsync(host =>
        {
            McpGuards.Plan(host);
            host.Stop();
            host.Report("stop_simulation");
            return McpViews.Status(host);
        });

    [McpServerTool(Name = "jump_to", Title = "Jump in time", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Moves the virtual clock; events between the current time and the new one are skipped, not sent. Jumping back does not "
                 + "repeat sent events - stop_simulation returns to the start of the plan.")]
    public static Task<SimulatorStatus> JumpTo(
        SimulatorAccess simulator,
        [Description("New virtual time, e.g. 2026-12-05T14:30:00.")] DateTime time) =>
        simulator.WriteAsync(host =>
        {
            McpGuards.Plan(host);
            host.JumpTo(time);
            host.Report(string.Create(CultureInfo.InvariantCulture, $"jump_to {time:yyyy-MM-dd HH:mm:ss}"));
            return McpViews.Status(host);
        });

    [McpServerTool(Name = "set_speed", Title = "Set speed", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Sets the time factor (virtual seconds per real second) to the nearest offered value at or above it: 1, 2, 5, 10, 30, 60, "
                 + "120, 240 or 600. The virtual time does not jump.")]
    public static Task<SimulatorStatus> SetSpeed(
        SimulatorAccess simulator,
        [Description("Time factor, 1-600.")] int speed) =>
        simulator.WriteAsync(host =>
        {
            if (speed is < 1 or > 600)
                throw new McpException("speed.range: The speed must be 1 to 600.");
            var applied = host.SetSpeed(speed);
            host.Report("set_speed " + applied.ToString(CultureInfo.InvariantCulture));
            return McpViews.Status(host);
        });

    [McpServerTool(Name = "wait_for_time", Title = "Wait for virtual time", ReadOnly = true, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Waits until the virtual clock reaches 'time' or the run stops - it pauses at the end of the section (until of plan_day), "
                 + "the user pauses it or no events are left - and returns the status; after the timeout returns timedOut. Use it instead "
                 + "of polling get_status while the simulation runs.")]
    public static async Task<TimeWait> WaitForTime(
        SimulatorAccess simulator,
        [Description("Virtual time to wait for, e.g. 2026-12-05T16:00:00; default = until the run pauses or no events are left.")] DateTime? time = null,
        [Description("Longest wait in seconds, 1-120.")] int timeoutSeconds = 30,
        CancellationToken cancellation = default)
    {
        if (timeoutSeconds is < 1 or > MaxWaitSeconds)
            throw new McpException($"wait.timeout: The timeout must be 1 to {MaxWaitSeconds} seconds.");

        // stav sa cita na vlakne okna, caka sa mimo neho
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);
        var watch = Stopwatch.StartNew();
        string? outcome;
        while ((outcome = await simulator.ReadAsync(host => WaitOutcome(McpGuards.Plan(host), time)).ConfigureAwait(false)) is null)
        {
            var left = timeout - watch.Elapsed;
            if (left <= TimeSpan.Zero)
            {
                outcome = "timedOut";
                break;
            }

            await Task.Delay(left < WaitPoll ? left : WaitPoll, cancellation).ConfigureAwait(false);
        }

        return new TimeWait(outcome, await simulator.ReadAsync(McpViews.Status).ConfigureAwait(false));
    }

    /// <summary>
    ///     Prečo čakanie wait_for_time skončilo, alebo <see langword="null" />, ak sa čaká ďalej.
    /// </summary>
    private static string? WaitOutcome(SimulationEngine engine, DateTime? time)
    {
        if (time is { } target && engine.VirtualTime >= target)
            return "reached";
        if (!engine.IsRunning)
            return "paused";

        return time is null && engine.NextEvent() is null ? "done" : null;
    }

    /// <summary>
    ///     Plán s ručnými zmenami sa zahodí len výslovne.
    /// </summary>
    private static void EnsureDiscard(ISimulatorHost host, bool discard)
    {
        if (discard || host.Engine?.Runs is not { } runs)
            return;

        var changed = runs.Count(run => run.IsChanged);
        if (changed > 0)
            throw new McpException($"plan.changed: The current plan has {changed} changed runs; pass discardChanges: true to discard them.");
    }

    private static DayScenario ReadScenario(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
            throw new McpException($"scenario.notFound: File '{path}' does not exist; give an absolute path.");

        try
        {
            return ScenarioFile.Read(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            throw new McpException("scenario.read: " + e.Message);
        }
    }
}
