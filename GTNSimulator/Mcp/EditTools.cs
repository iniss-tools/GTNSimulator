using System.ComponentModel;
using GTNSimulator.Mcp.Results;
using GTNSimulator.Simulation;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace GTNSimulator.Mcp;

/// <summary>
///     Nástroje MCP, ktoré menia plán dňa - aj počas behu. Meniť sa dá len to, čo INISS ešte nedostal; čo už dostal,
///     simulátor opraví dodatočnou správou (nová vlaková cesta po zmene koľaje, nový dôvod meškania).
/// </summary>
[McpServerToolType]
internal static class EditTools
{
    [McpServerTool(Name = "set_run_delay", Title = "Set delay", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Sets the arrival and/or departure delay of a train run in minutes. A new arrival delay shifts the departure by the same "
                 + "amount unless the stop would get shorter than one minute; a delay the train leaves the station with carries over to the "
                 + "next simulated stations. The arrival cannot change after it was reported.")]
    public static Task<RunChangeResult> SetRunDelay(
        SimulatorAccess simulator,
        [Description(McpGuards.TrainDescription)] string train,
        [Description(McpGuards.StationDescription)] string? station = null,
        [Description(McpGuards.AtDescription)] DateTime? at = null,
        [Description("Arrival delay in minutes; negative = early (at most 60).")] int? arrival = null,
        [Description("Departure delay in minutes.")] int? departure = null)
    {
        if (arrival is null && departure is null)
            throw new McpException("delay.none: Give arrival or departure.");

        return Edit(simulator, train, station, at, "set_run_delay", (run, context) =>
        {
            var error = arrival is { } a ? PlanEditing.SetArrivalDelay(run, TimeSpan.FromMinutes(a), context) : PlanEditError.None;
            return error == PlanEditError.None && departure is { } d ? PlanEditing.SetDepartureDelay(run, TimeSpan.FromMinutes(d), context) : error;
        });
    }

    [McpServerTool(Name = "add_delay", Title = "Add delay", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Adds minutes of delay to several runs at once - to the arrival when it was not reported yet, otherwise to the departure. "
                 + "Either the given trains, or every run that is neither finished nor suppressed and is at the station at or after 'from' "
                 + "(e.g. a line closure). The delay carries over to the next simulated stations.")]
    public static Task<BulkChangeResult> AddDelay(
        SimulatorAccess simulator,
        [Description("Minutes to add; negative = less delay.")] int minutes,
        [Description("Train numbers; each must be one run (give station when trains pass several stations).")] string[]? trains = null,
        [Description("Station number or name; empty = all simulated stations.")] string? station = null,
        [Description("Without trains: runs at the station at or after this time.")] DateTime? from = null) =>
        simulator.WriteAsync(host =>
        {
            var engine = McpGuards.Plan(host);
            var stations = McpGuards.Stations(host);
            List<TrainRun> runs;
            if (trains is { Length: > 0 })
            {
                runs = trains.Select(number => McpGuards.Run(engine, stations, number, station, null)).Distinct().ToList();
            }
            else if (from is { } start)
            {
                var place = McpGuards.OptionalStation(stations, station);
                runs = McpGuards.Runs(engine).Where(run => (place is null || ReferenceEquals(run.Station, place)) && !run.IsFinished && !run.Suppressed
                                                           && (run.ActualArrival ?? run.ActualDeparture) >= start).ToList();
            }
            else
            {
                throw new McpException("delay.runs: Give trains or from.");
            }

            var extra = TimeSpan.FromMinutes(minutes);
            var failed = engine.Edit(runs, (run, context) => PlanEditing.AddDelay(run, extra, context));
            host.Report(string.Create(CultureInfo.InvariantCulture, $"add_delay {minutes} min: {runs.Count - failed.Count} runs"));
            return new BulkChangeResult(runs.Count - failed.Count, failed.Select(item => McpViews.Failure(item.Key, item.Value)).ToList());
        });

    [McpServerTool(Name = "set_run_track", Title = "Set track", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Puts a train run on another track of its station. Occupation is not checked - get_run shows trains sharing the track. "
                 + "When the route was already reported, a new route with the new track is sent.")]
    public static Task<RunChangeResult> SetRunTrack(
        SimulatorAccess simulator,
        [Description(McpGuards.TrainDescription)] string train,
        [Description("Track key from get_station.")] string track,
        [Description(McpGuards.StationDescription)] string? station = null,
        [Description(McpGuards.AtDescription)] DateTime? at = null) =>
        Edit(simulator, train, station, at, "set_run_track", (run, context) => PlanEditing.SetTrack(run, McpGuards.FindTrack(run.Station, track), context));

    [McpServerTool(Name = "set_delay_reason", Title = "Set delay reason", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Sets the delay reason the run sends in message 0805 (INISS 3.39 only); 0 = no reason. When a reason was already sent, "
                 + "a new 0805 follows, with 00 when the reason is cleared.")]
    public static Task<RunChangeResult> SetDelayReason(
        SimulatorAccess simulator,
        [Description(McpGuards.TrainDescription)] string train,
        [Description("Reason number from get_station, 0-99.")] int reason,
        [Description(McpGuards.StationDescription)] string? station = null,
        [Description(McpGuards.AtDescription)] DateTime? at = null) =>
        Edit(simulator, train, station, at, "set_delay_reason", (run, context) => run.Iniss2
            ? throw new McpException("reason.iniss2: The INISS2 server does not take delay reasons (message 0805).")
            : PlanEditing.SetDelayReason(run, reason, context));

    [McpServerTool(Name = "suppress_run", Title = "Suppress messages", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Stops (or resumes) messages about a train run - GTN has no cancellation message, this shows what INISS does when nothing "
                 + "comes. When resumed, everything not reported yet is sent, also events whose time passed, with their time.")]
    public static Task<RunChangeResult> SuppressRun(
        SimulatorAccess simulator,
        [Description(McpGuards.TrainDescription)] string train,
        [Description(McpGuards.StationDescription)] string? station = null,
        [Description(McpGuards.AtDescription)] DateTime? at = null,
        [Description("true = send nothing about the train, false = send again.")] bool suppressed = true) =>
        Edit(simulator, train, station, at, "suppress_run", (run, context) => PlanEditing.SetSuppressed(run, suppressed, context));

    [McpServerTool(Name = "revert_run", Title = "Revert run", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Returns a train run to the values the model drew and resumes its messages. What was reported stays.")]
    public static Task<RunChangeResult> RevertRun(
        SimulatorAccess simulator,
        [Description(McpGuards.TrainDescription)] string train,
        [Description(McpGuards.StationDescription)] string? station = null,
        [Description(McpGuards.AtDescription)] DateTime? at = null) =>
        Edit(simulator, train, station, at, "revert_run", PlanEditing.Revert);

    [McpServerTool(Name = "send_event_now", Title = "Send event now", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true,
        UseStructuredContent = true)]
    [Description("Reports an event of a train run at the current virtual time, also while paused: arrival and departure change the delay "
                 + "to now minus the timetable, a route or delay reason only moves to now. Departure of a train that has not arrived "
                 + "arrives it at the same moment.")]
    public static Task<RunChangeResult> SendEventNow(
        SimulatorAccess simulator,
        [Description(McpGuards.TrainDescription)] string train,
        [Description("Event: " + McpText.EventKeys + "; default = the next pending event of the run.")] string? @event = null,
        [Description(McpGuards.StationDescription)] string? station = null,
        [Description(McpGuards.AtDescription)] DateTime? at = null) =>
        Edit(simulator, train, station, at, "send_event_now", (run, context) =>
        {
            var kind = string.IsNullOrWhiteSpace(@event) ? run.NextEvent?.Kind : McpText.EventKind(@event);
            return kind is { } value ? PlanEditing.SendNow(run, value, context) : PlanEditError.NotPending;
        }, true);

    [McpServerTool(Name = "close_track", Title = "Close track", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Track closure: trains that hold the track in the interval move to the first track free for their whole stay, a track at "
                 + "the same platform first. A train already standing on the track stays. The simulator keeps no closure - later changes "
                 + "can put a train on the track again.")]
    public static Task<ClosureResult> CloseTrack(
        SimulatorAccess simulator,
        [Description("Track key from get_station.")] string track,
        [Description("Start of the closure.")] DateTime from,
        [Description("End of the closure.")] DateTime to,
        [Description(McpGuards.StationDescription)] string? station = null) =>
        simulator.WriteAsync(host =>
        {
            if (to <= from)
                throw new McpException("closure.range: The closure must end after it starts.");
            var engine = McpGuards.Plan(host);
            var place = McpGuards.Station(McpGuards.Stations(host), station);
            var closed = McpGuards.FindTrack(place, track);
            var runs = McpGuards.Runs(engine).Where(run => ReferenceEquals(run.Station, place)).ToList();
            var affected = TrackClosure.Affected(runs, closed, from, to);
            var candidates = TrackClosure.Candidates(place.Tracks, closed, host.ExcludedTracks(place));
            var failed = engine.Edit(affected, (run, context) => TrackClosure.MoveOff(run, runs, candidates, context));
            host.Report(string.Create(CultureInfo.InvariantCulture, $"close_track {closed.Key} {from:HH:mm}-{to:HH:mm}: {affected.Count - failed.Count}/{affected.Count}"));
            return new ClosureResult(place.StationId, closed.Key, from, to,
                affected.Where(run => !failed.ContainsKey(run)).Select(run => new TrackMove(run.Train.Number, run.FirstPlanned, run.Track?.Key ?? "")).ToList(),
                failed.Select(item => McpViews.Failure(item.Key, item.Value)).ToList());
        });

    /// <summary>
    ///     Zmena jednej jazdy cez jadro (prenesie meškanie do ďalších staníc); chyba je chyba nástroja.
    /// </summary>
    private static Task<RunChangeResult> Edit(SimulatorAccess simulator, string train, string? station, DateTime? at, string tool,
        Func<TrainRun, PlanEditContext, PlanEditError> edit, bool sendNow = false) =>
        simulator.WriteAsync(host =>
        {
            var engine = McpGuards.Plan(host);
            var run = McpGuards.Run(engine, McpGuards.Stations(host), train, station, at);
            var error = engine.Edit(run, edit);
            if (error != PlanEditError.None)
                throw McpGuards.EditFailed(run, error);

            // "teraz" znamena teraz aj pri pozastavenej simulacii
            if (sendNow)
                engine.Pump(engine.VirtualTime);

            host.Report($"{tool} {run.Train.Number} ({McpGuards.Name(run.Station)})");
            return new RunChangeResult(McpViews.Run(run, host), McpViews.Following(run, host));
        });
}
