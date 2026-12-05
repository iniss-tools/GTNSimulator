using System.ComponentModel;
using GTNSimulator.Mcp.Results;
using GTNSimulator.Simulation;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace GTNSimulator.Mcp;

/// <summary>
///     Nástroje MCP nad stavom simulátora a grafikonom staníc.
/// </summary>
[McpServerToolType]
internal static class StatusTools
{
    private const int MaxLimit = 500;

    [McpServerTool(Name = "get_status", Title = "Simulator status", ReadOnly = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("State of GTNSimulator: the open timetable with its stations, the planned day with virtual time, speed and progress, "
                 + "the connection to INISS, the watched GTN.LOG and the last message record. Call it first.")]
    public static Task<SimulatorStatus> GetStatus(SimulatorAccess simulator) => simulator.ReadAsync(McpViews.Status);

    [McpServerTool(Name = "get_station", Title = "Station", ReadOnly = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Tracks of a simulated station (which ones a train can be put on and which the simulator never assigns) and the delay "
                 + "reasons of its sound bank (INISS 3.39).")]
    public static Task<StationDetail> GetStation(
        SimulatorAccess simulator,
        [Description(McpGuards.StationDescription)] string? station = null) =>
        simulator.ReadAsync(host =>
        {
            var item = McpGuards.Station(McpGuards.Stations(host), station);
            var excluded = host.ExcludedTracks(item);
            var tracks = item.Tracks.Where(track => track != GVDEditor.Domain.Entities.Track.None)
                .Select(track => new TrackInfo(track.Key, track.Name ?? "", string.IsNullOrEmpty(track.Platform?.Key) ? null : track.Platform.Key,
                    TrackAllocator.CanUse(track), excluded.Contains(track.Key)))
                .ToList();
            var reasons = item.IsIniss2
                ? []
                : host.DelayReasons.Select(reason => new ReasonInfo(reason.Number, reason.Key, reason.Text, reason.Usable)).ToList();
            return new StationDetail(item.StationId, item.Info.ThisStation.Name, Gtn.StationCodec.Encode(item.StationId), tracks, reasons);
        });

    [McpServerTool(Name = "list_trains", Title = "Timetable trains", ReadOnly = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Trains of the station timetables as the simulator read them, ordered by station and time. Filters are optional and "
                 + "combine: station, text in the number or name and a day the train runs on.")]
    public static Task<TrainList> ListTrains(
        SimulatorAccess simulator,
        [Description("Station number or name; empty = all simulated stations.")] string? station = null,
        [Description("Text in the train number or name.")] string? text = null,
        [Description("Only trains running through the station on this day.")] DateOnly? day = null,
        [Description("Trains to skip.")] int offset = 0,
        [Description("Most trains to return, 1-500.")] int limit = 100) =>
        simulator.ReadAsync(host =>
        {
            if (limit is < 1 or > MaxLimit)
                throw new McpException($"trains.limit: The limit must be 1 to {MaxLimit}.");
            var stations = McpGuards.Stations(host);
            var place = McpGuards.OptionalStation(stations, station);
            var matching = stations
                .Where(item => place is null || ReferenceEquals(item, place))
                .SelectMany(item => item.Trains.Select(train => (Station: item, Train: train)))
                .Where(item => text is null || Contains(item.Train.Number, text) || Contains(item.Train.Name, text))
                .Where(item => day is not { } date || item.Station.RunsOn(item.Train, date.ToDateTime(TimeOnly.MinValue)))
                .OrderBy(item => stations.IndexOf(item.Station))
                .ThenBy(item => item.Train.Arrival ?? item.Train.Departure)
                .ToList();
            var trains = matching.Skip(Math.Max(0, offset)).Take(limit).Select(item =>
            {
                var (gvd, train) = item;
                return new TrainItem(gvd.StationId, train.Number, gvd.Iniss2?.ArrivalNumber(train) ?? train.Number,
                    gvd.Iniss2?.DepartureNumber(train) ?? train.Number, train.Type?.Key ?? "", train.Name ?? "", train.StartingStation?.Name,
                    train.Arrival, train.Departure, train.EndingStation?.Name, train.Track?.Key ?? "", train.DateLimitText ?? "");
            }).ToList();
            return new TrainList(matching.Count, trains);
        });

    private static bool Contains(string? value, string text) => value?.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase) == true;
}
