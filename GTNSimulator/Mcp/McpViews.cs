using GTNSimulator.Data;
using GTNSimulator.Gtn;
using GTNSimulator.Mcp.Results;
using GTNSimulator.Monitor;
using GTNSimulator.Simulation;

namespace GTNSimulator.Mcp;

/// <summary>
///     Výsledky nástrojov zo stavu simulátora - volá sa na vlákne okna.
/// </summary>
internal static class McpViews
{
    /// <summary>
    ///     Celkový stav simulátora.
    /// </summary>
    public static SimulatorStatus Status(ISimulatorHost host) =>
        new(Gvd(host), host.Engine is { Timeline: not null } engine ? Plan(engine, host.Speed) : null, Connection(host), host.Journal.Last);

    /// <summary>
    ///     Otvorený grafikon, alebo <see langword="null" />.
    /// </summary>
    public static GvdSummary? Gvd(ISimulatorHost host)
    {
        if (host.Stations is not { } stations)
            return null;

        return new GvdSummary(host.GvdDirectory ?? "", stations.IsIniss2 ? "iniss2" : "iniss339", stations.Iniss2?.Group, stations.Iniss2?.GtnPort,
            stations.Min(station => station.Info.StartValidData), stations.Max(station => station.Info.EndValidData),
            stations.Select(station => new StationSummary(station.StationId, station.Info.ThisStation.Name, StationCodec.Encode(station.StationId),
                station.Trains.Count, station.Tracks.Count(TrackAllocator.CanUse),
                host.ExcludedTracks(station).Order(StringComparer.OrdinalIgnoreCase).ToList())).ToList());
    }

    /// <summary>
    ///     Naplánovaný deň a beh.
    /// </summary>
    public static PlanSummary Plan(SimulationEngine engine, int speed)
    {
        var runs = engine.Runs ?? [];
        var (done, total) = engine.Progress();
        var next = engine.NextEvent();

        return new PlanSummary(DateOnly.FromDateTime(engine.Day), engine.PlannedFrom, engine.VirtualTime, engine.IsRunning, engine.Until, speed, engine.Options.Seed,
            runs.Count, runs.Count(run => run.IsChanged), done, total,
            next is null ? null : new NextEvent(next.Time, McpText.Of(next.Kind), next.Run.Train.Number, next.Run.Station.StationId),
            engine.SkippedDuplicates.Select(skipped => skipped.Train.Number).Distinct().ToList(),
            engine.SkippedBuses.Select(skipped => skipped.Train.Number).Distinct().ToList());
    }

    /// <summary>
    ///     Spojenie s INISSom.
    /// </summary>
    public static ConnectionInfo Connection(ISimulatorHost host)
    {
        var (connected, address, port) = host.Connection;
        var log = host.GtnLogPath;
        return new ConnectionInfo(connected, address, port, host.SendToIniss, host.SentCount, log, log is not null && File.Exists(log));
    }

    /// <summary>
    ///     Jazda v zozname.
    /// </summary>
    public static RunItem Run(TrainRun run, ISimulatorHost host)
    {
        var next = run.Suppressed ? null : run.NextEvent;
        var response = host.Response(run);

        return new RunItem(run.Train.Number, run.ArrivalNumber, run.DepartureNumber, run.Station.StationId, run.Train.Type?.Key ?? "",
            run.Train.Name ?? "", run.PlannedArrival, run.PlannedDeparture, McpText.Minutes(run.ArrivalDelay), McpText.Minutes(run.DepartureDelay),
            run.Track?.Key ?? "", McpText.Of(run.TrackSource), run.DelayReason, run.Suppressed, run.IsChanged, run.IsFinished,
            next is null ? null : McpText.Of(next.Kind), next?.Time, response?.Summary, response?.Ok);
    }

    /// <summary>
    ///     Jazda so všetkými udalosťami a správami.
    /// </summary>
    public static RunDetail RunDetail(TrainRun run, SimulationEngine engine, ISimulatorHost host)
    {
        var drawn = run.Drawn;
        var runs = engine.Runs ?? [];
        var events = run.Events.Select(simEvent => new EventInfo(McpText.Of(simEvent.Kind), simEvent.PlannedTime, simEvent.Time, simEvent.Track?.Key ?? "",
            simEvent.Kind == SimEventKind.DelayReason ? simEvent.DelayReason : null, McpText.Of(simEvent.State), simEvent.IsCorrection,
            Wire(engine, simEvent))).ToList();

        return new RunDetail(Run(run, host),
            new DrawnValues(McpText.Minutes(drawn.ArrivalDelay), McpText.Minutes(drawn.DepartureDelay), drawn.Track?.Key ?? "", McpText.Of(drawn.TrackSource),
                drawn.DelayReason),
            run.OccupiedFrom, run.OccupiedTo, Link(run.Previous), Link(run.Next), events,
            PlanConflicts.With(run, runs).Select(other =>
                    string.Create(CultureInfo.InvariantCulture, $"{other.Train.Number} on track {other.Track?.Key} {other.OccupiedFrom:HH:mm}-{other.OccupiedTo:HH:mm}"))
                .ToList());
    }

    /// <summary>
    ///     Jazdy vlaku v nasledujúcich simulovaných staniciach.
    /// </summary>
    public static IReadOnlyList<RunItem> Following(TrainRun run, ISimulatorHost host)
    {
        var following = new List<RunItem>();
        for (var next = run.Next; next is not null; next = next.Next)
            following.Add(Run(next, host));
        return following;
    }

    /// <summary>
    ///     Záznam denníka.
    /// </summary>
    public static MessageItem Message(JournalEntry entry) =>
        new(entry.Sequence, entry.Time, McpText.Of(entry.Kind), entry.Message, entry.Station, entry.Train,
            entry.Event is { } kind ? McpText.Of(kind) : null, entry.Result, entry.Ok, entry.ReplyTo, entry.Logged);

    /// <summary>
    ///     Jazda zlyhala - pre hromadné zmeny.
    /// </summary>
    public static RunFailure Failure(TrainRun run, PlanEditError error) =>
        new(run.Train.Number, run.Station.StationId, McpText.Of(error), McpText.Describe(error));

    private static RunLink? Link(TrainRun? run) =>
        run is null ? null : new RunLink(run.Station.StationId, run.Station.Info.ThisStation.Name, run.FirstPlanned);

    private static string Wire(SimulationEngine engine, SimEvent simEvent)
    {
        try
        {
            return GtnEncoder.Encode(engine.Messages.Build(simEvent));
        }
        catch (ArgumentException e)
        {
            return "(cannot encode: " + e.Message + ")";
        }
    }
}
