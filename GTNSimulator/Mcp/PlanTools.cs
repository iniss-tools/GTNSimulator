using System.ComponentModel;
using GTNSimulator.Mcp.Results;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace GTNSimulator.Mcp;

/// <summary>
///     Nástroje MCP nad plánom dňa - jazdy vlakov, ich udalosti a správy.
/// </summary>
[McpServerToolType]
internal static class PlanTools
{
    private const int MaxLimit = 500;

    [McpServerTool(Name = "list_runs", Title = "Plan of the day", ReadOnly = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Train runs of the planned day in time order: planned times, drawn or changed delays and track, delay reason, whether "
                 + "messages are suppressed, the next pending event and INISS's last result for the run. Filters are optional and combine.")]
    public static Task<RunList> ListRuns(
        SimulatorAccess simulator,
        [Description("Station number or name; empty = all simulated stations.")] string? station = null,
        [Description("Text in the train number or name.")] string? text = null,
        [Description("pending = not finished yet, finished, changed = changed by the user or an agent, rejected = INISS rejected the last message; empty = all.")]
        string? state = null,
        [Description("Only runs at the station at or after this time (actual arrival or departure).")] DateTime? from = null,
        [Description("Only runs at the station at or before this time.")] DateTime? to = null,
        [Description("Runs to skip.")] int offset = 0,
        [Description("Most runs to return, 1-500.")] int limit = 100) =>
        simulator.ReadAsync(host =>
        {
            if (limit is < 1 or > MaxLimit)
                throw new McpException($"runs.limit: The limit must be 1 to {MaxLimit}.");
            var engine = McpGuards.Plan(host);
            var stations = McpGuards.Stations(host);
            var place = McpGuards.OptionalStation(stations, station);
            var filter = state?.Trim().ToLowerInvariant() switch
            {
                null or "" or "all" => (Func<Simulation.TrainRun, bool>)(_ => true),
                "pending" => run => !run.IsFinished,
                "finished" => run => run.IsFinished,
                "changed" => run => run.IsChanged,
                "rejected" => run => host.Response(run) is { Ok: false },
                _ => throw new McpException($"runs.state: Unknown state '{state}'; states: pending, finished, changed, rejected.")
            };
            var matching = McpGuards.Runs(engine)
                .Where(run => place is null || ReferenceEquals(run.Station, place))
                .Where(run => text is null || McpGuards.IsTrain(run, text.Trim()) || run.Train.Name?.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase) == true
                              || run.Train.Number.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase))
                .Where(filter)
                .Where(run => from is not { } start || run.LastActual >= start)
                .Where(run => to is not { } end || (run.ActualArrival ?? run.ActualDeparture) <= end)
                .OrderBy(run => run.ActualArrival ?? run.ActualDeparture)
                .ThenBy(run => stations.IndexOf(run.Station))
                .ToList();
            return new RunList(DateOnly.FromDateTime(engine.Day), engine.VirtualTime, matching.Count,
                matching.Skip(Math.Max(0, offset)).Take(limit).Select(run => McpViews.Run(run, host)).ToList());
        });

    [McpServerTool(Name = "get_run", Title = "Train run", ReadOnly = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("One train run of the planned day: values the model drew, track occupation, runs in the previous and next simulated "
                 + "station, trains sharing the track and every event with its state and the exact GTN message text.")]
    public static Task<RunDetail> GetRun(
        SimulatorAccess simulator,
        [Description(McpGuards.TrainDescription)] string train,
        [Description(McpGuards.StationDescription)] string? station = null,
        [Description(McpGuards.AtDescription)] DateTime? at = null) =>
        simulator.ReadAsync(host =>
        {
            var engine = McpGuards.Plan(host);
            var run = McpGuards.Run(engine, McpGuards.Stations(host), train, station, at);
            return McpViews.RunDetail(run, engine, host);
        });
}
