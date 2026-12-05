using System.ComponentModel;
using GTNSimulator.Data;
using GTNSimulator.Gtn;
using GTNSimulator.Mcp.Results;
using GTNSimulator.Monitor;
using GTNSimulator.Simulation;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace GTNSimulator.Mcp;

/// <summary>
///     Nástroje MCP nad správami: denník odoslaných správ a odpovedí INISSu, čakanie na ne a ručná správa.
/// </summary>
[McpServerToolType]
internal static class MessageTools
{
    private const int MaxLimit = 500;
    private const int MaxWaitSeconds = 120;

    private const string KindsDescription = "Only these record kinds: sent, logged, failed, manual, response; empty = all.";

    [McpServerTool(Name = "get_messages", Title = "Message journal", ReadOnly = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Journal of GTN messages since GTNSimulator started: plan events sent to INISS (or only logged, or not sent with the "
                 + "reason), manual messages and INISS's result for each message read from its GTN.LOG, paired with the message it answers. "
                 + "Pass after = last from a previous call to see only newer records.")]
    public static Task<MessageList> GetMessages(
        SimulatorAccess simulator,
        [Description("Return records after this sequence; 0 = from the oldest kept record.")] long after = 0,
        [Description("Only records of this train number.")] string? train = null,
        [Description("Only records of this station (number or name).")] string? station = null,
        [Description(KindsDescription)] string[]? kinds = null,
        [Description("Most records to return, 1-500.")] int limit = 100) =>
        simulator.ReadAsync(host =>
        {
            if (limit is < 1 or > MaxLimit)
                throw new McpException($"messages.limit: The limit must be 1 to {MaxLimit}.");
            var filter = Filter(host, train, station, kinds);
            var matching = host.Journal.After(after).Where(filter).ToList();
            var page = matching.Take(limit).ToList();
            return new MessageList(host.Journal.Last, page.Count > 0 ? page[^1].Sequence : Math.Max(after, host.Journal.Last), matching.Count > limit,
                page.Select(McpViews.Message).ToList());
        });

    [McpServerTool(Name = "wait_for_messages", Title = "Wait for messages", ReadOnly = true, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Waits until a journal record newer than 'after' matches the filter - a message about a train is sent or INISS's result "
                 + "for it appears in GTN.LOG - and returns the matching records; after the timeout returns timedOut. Use it instead of "
                 + "polling get_messages while the simulation runs.")]
    public static async Task<MessageWait> WaitForMessages(
        SimulatorAccess simulator,
        [Description("Wait for records after this sequence (last from get_status, get_messages or the previous wait).")] long after,
        [Description("Only records of this train number.")] string? train = null,
        [Description("Only records of this station (number or name).")] string? station = null,
        [Description(KindsDescription)] string[]? kinds = null,
        [Description("Longest wait in seconds, 1-120.")] int timeoutSeconds = 30,
        CancellationToken cancellation = default)
    {
        if (timeoutSeconds is < 1 or > MaxWaitSeconds)
            throw new McpException($"wait.timeout: The timeout must be 1 to {MaxWaitSeconds} seconds.");

        // podmienka sa zostavi na vlakne okna (stanica podla nazvu), caka sa mimo neho
        var filter = await simulator.ReadAsync(host => Filter(host, train, station, kinds)).ConfigureAwait(false);
        var found = await simulator.Journal.WaitAsync(after, filter, TimeSpan.FromSeconds(timeoutSeconds), cancellation).ConfigureAwait(false);
        var time = await simulator.ReadAsync(host => host.Engine is { Timeline: not null } engine ? engine.VirtualTime : (DateTime?)null).ConfigureAwait(false);
        return new MessageWait(found.Count == 0, simulator.Journal.Last, time, found.Select(McpViews.Message).ToList());
    }

    [McpServerTool(Name = "send_message", Title = "Send manual message", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true,
        UseStructuredContent = true)]
    [Description("Sends one GTN message to INISS outside the plan, like the Manual message panel: 0802 arrival, 0803 departure, 0804 "
                 + "train route, 0805 delay reason and 0806 transfer announcement (0805 and 0806 only INISS 3.39). Fields left out are taken "
                 + "from the train's run in the plan: track, and on INISS2 the regular time and the train number for the direction. Give "
                 + "text to send an exact message instead. INISS acts on it at once - on a live INISS it changes real announcements.")]
    public static Task<SendResult> SendMessage(
        SimulatorAccess simulator,
        [Description("Message type: 0802, 0803, 0804, 0805 or 0806.")] string type,
        [Description("Train number.")] string train,
        [Description(McpGuards.StationDescription)] string? station = null,
        [Description("Time in the message; default = virtual time of the plan (0806 always the real time - INISS compares it with its clock).")]
        DateTime? time = null,
        [Description("Track (0802-0804); default = track of the run in the plan.")] string? track = null,
        [Description("Line track the train leaves to (0803, 0804).")] string? lineTrack = null,
        [Description("Regular (planned) time INISS pairs the train by (0802-0804); default on INISS2 = planned time of the run.")] DateTime? regularTime = null,
        [Description("Route kind of 0804: entry, exit or trainNumberSet.")] string routeKind = "entry",
        [Description("Delay reason number of 0805; 0 clears the reason.")] int delayReason = 0,
        [Description("0806: express transfer (Shift+F8 in INISS) instead of the normal one (F8).")] bool express = false,
        [Description("Exact message text to send instead of the fields (the other parameters are then ignored).")] string? text = null) =>
        simulator.WriteAsync(host =>
        {
            var stations = McpGuards.Stations(host);
            string wire;
            string? warning = null;
            if (!string.IsNullOrWhiteSpace(text))
            {
                wire = text.Trim();
            }
            else
            {
                var message = Build(host, stations, type, train, station, time, track, lineTrack, regularTime, routeKind, delayReason, express);
                try
                {
                    wire = GtnEncoder.Encode(message);
                }
                catch (ArgumentException e)
                {
                    throw new McpException("message.invalid: " + e.Message);
                }

                if (stations.IsIniss2 && message.RegularTime is null)
                    warning = "INISS2 discards a message without the regular time.";
            }

            string? decoded = null;
            if (GtnEncoder.TryDecode(wire, out var read, out var error))
                decoded = read.ToString();
            else
                warning = $"INISS cannot read the message and logs '{error}'.";

            if (host.Send(wire) is { } failed)
                throw new McpException("message.notSent: " + failed + (host.Connection.Connected ? "" : " Connect first with connect."));

            host.Report("send_message " + wire);
            return new SendResult(host.Journal.Last, wire, decoded, warning);
        });

    /// <summary>
    ///     Správa z parametrov nástroja; čo chýba, doplní jazda vlaku v pláne.
    /// </summary>
    private static GtnMessage Build(ISimulatorHost host, GvdStations stations, string type, string train, string? station, DateTime? time, string? track,
        string? lineTrack, DateTime? regularTime, string routeKind, int delayReason, bool express)
    {
        var messageType = GtnMessageType.FromCode(type.Trim()) ?? throw new McpException($"message.type: Unknown message type '{type}'; types: 0802, 0803, 0804, 0805, 0806.");
        if (stations.IsIniss2 && (messageType == GtnMessageType.DelayReason || messageType == GtnMessageType.Transfer))
            throw new McpException("message.iniss2: The INISS2 server takes only 0802, 0803 and 0804.");
        if (string.IsNullOrWhiteSpace(train))
            throw new McpException("message.train: Give the train number.");

        var place = McpGuards.Station(stations, station);
        var number = train.Trim();
        var engine = host.Engine is { Timeline: not null } planned ? planned : null;
        var run = engine?.Runs?.FirstOrDefault(candidate => ReferenceEquals(candidate.Station, place) && McpGuards.IsTrain(candidate, number));

        var message = new GtnMessage
        {
            Type = messageType,
            StationField = StationCodec.Encode(place.StationId),
            TrainNumber = number,
            Time = time ?? (messageType == GtnMessageType.Transfer || engine is null ? DateTime.Now : engine.VirtualTime)
        };

        if (messageType == GtnMessageType.DelayReason)
        {
            if (delayReason is < 0 or > 99)
                throw new McpException("message.reason: The delay reason must be 0 to 99.");
            message.DelayReason = GtnEncoder.FormatDelayReason(delayReason);
            return message;
        }

        if (messageType == GtnMessageType.Transfer)
        {
            message.TransferKind = express ? GtnTransferKind.Express : GtnTransferKind.Normal;
            return message;
        }

        if (messageType == GtnMessageType.Route)
            message.RouteKind = routeKind.Trim().ToLowerInvariant() switch
            {
                "entry" => GtnRouteKind.Entry,
                "exit" => GtnRouteKind.Exit,
                "trainnumberset" => GtnRouteKind.TrainNumberSet,
                _ => throw new McpException($"message.routeKind: Unknown route kind '{routeKind}'; kinds: entry, exit, trainNumberSet.")
            };

        message.Track = track?.Trim() ?? run?.Track?.Key ?? "";
        if (messageType != GtnMessageType.Arrival && !string.IsNullOrWhiteSpace(lineTrack))
            message.LineTrack = lineTrack.Trim();

        // server INISS2 paruje vjazdovu cestu podla prichodu a cislo vlaku berie podla smeru
        var arriving = messageType == GtnMessageType.Arrival || (messageType == GtnMessageType.Route && message.RouteKind == GtnRouteKind.Entry);
        message.RegularTime = regularTime;
        if (regularTime is null && run is { Iniss2: true })
        {
            message.RegularTime = arriving ? run.PlannedArrival ?? run.PlannedDeparture : run.PlannedDeparture ?? run.PlannedArrival;
            message.TrainNumber = arriving ? run.ArrivalNumber : run.DepartureNumber;
        }

        return message;
    }

    /// <summary>
    ///     Podmienka záznamov podľa vlaku, stanice a druhu.
    /// </summary>
    private static Func<JournalEntry, bool> Filter(ISimulatorHost host, string? train, string? station, string[]? kinds)
    {
        int? stationId = string.IsNullOrWhiteSpace(station) ? null : McpGuards.Station(McpGuards.Stations(host), station).StationId;
        // cislo vlaku moze byt v spravach ine pri prichode a odchode (INISS2) - plati kazde cislo jazd vlaku
        var numbers = string.IsNullOrWhiteSpace(train) ? null : new HashSet<string>(StringComparer.OrdinalIgnoreCase) { train.Trim() };
        if (numbers is not null && host.Engine?.Runs is { } runs)
        {
            foreach (var run in runs.Where(run => McpGuards.IsTrain(run, train!.Trim())))
                numbers.UnionWith([run.Train.Number, run.ArrivalNumber, run.DepartureNumber]);
        }

        var allowed = kinds is { Length: > 0 }
            ? kinds.Select(Kind).ToHashSet()
            : null;

        return entry => (numbers is null || entry.Train is not null && numbers.Contains(entry.Train))
                        && (stationId is null || entry.Station == stationId)
                        && (allowed is null || allowed.Contains(entry.Kind));
    }

    private static JournalKind Kind(string key)
    {
        foreach (var kind in Enum.GetValues<JournalKind>())
        {
            if (string.Equals(McpText.Of(kind), key.Trim(), StringComparison.OrdinalIgnoreCase))
                return kind;
        }

        throw new McpException($"messages.kind: Unknown record kind '{key}'; kinds: sent, logged, failed, manual, response.");
    }
}
