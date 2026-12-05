using GTNSimulator.Data;
using GTNSimulator.Gtn;
using GTNSimulator.Mcp;
using GTNSimulator.Monitor;
using GTNSimulator.Simulation;
using ModelContextProtocol;
using ToolsCore.Iniss.Tools;

namespace GTNSimulatorTests.Mcp;

/// <summary>
///     Hostiteľ nástrojov MCP bez okna: skutočné jadro simulácie a denník správ, spojenie s INISSom len ako zoznam
///     odoslaných správ. Robí to isté ako hlavné okno, len bez zobrazenia.
/// </summary>
internal sealed class TestSimulatorHost : ISimulatorHost, IDisposable
{
    private readonly Dictionary<TrainRun, GtnLogEntry> _responses = [];

    public TestSimulatorHost(GvdStations? stations = null, string? directory = null)
    {
        Stations = stations;
        GvdDirectory = directory;
    }

    public GvdStations? Stations { get; private set; }

    public string? GvdDirectory { get; private set; }

    public SimulationEngine? Engine { get; private set; }

    public bool Connected { get; set; }

    public (bool Connected, string Host, int Port) Connection => (Connected, "127.0.0.1", Stations?.Iniss2?.GtnPort ?? 1090);

    public bool SendToIniss { get; set; } = true;

    public int SentCount { get; private set; }

    public string? GtnLogPath { get; set; }

    public MessageJournal Journal { get; } = new();

    public IReadOnlyList<DelayReason> DelayReasons { get; set; } = [];

    public HashSet<string> Excluded { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Správy, ktoré by odišli INISSu.
    /// </summary>
    public List<string> Sent { get; } = [];

    /// <summary>
    ///     Záznamy agenta v okne.
    /// </summary>
    public List<string> Reports { get; } = [];

    /// <summary>
    ///     Okno má otvorený dialóg.
    /// </summary>
    public bool Busy { get; set; }

    public int Speed { get; private set; } = 60;

    public ISet<string> ExcludedTracks(GvdData station) => Excluded;

    public GtnLogEntry? Response(TrainRun run) => _responses.GetValueOrDefault(run);

    /// <summary>
    ///     Odpoveď INISSu z jeho logu ako pri sledovaní GTN.LOG.
    /// </summary>
    public void Respond(TrainRun run, GtnLogEntry entry)
    {
        _responses[run] = entry;
        Journal.AddResponse(entry);
    }

    public void EnsureIdle()
    {
        if (Busy)
            throw new McpException("simulator.busy: test");
    }

    public void Report(string text) => Reports.Add(text);

    public string? Connect()
    {
        Connected = true;
        return null;
    }

    public void Disconnect() => Connected = false;

    public string? OpenGvd(string directory, IReadOnlyList<string>? stations)
    {
        try
        {
            GvdStations loaded;
            if (stations is not null)
            {
                var grafikon = Iniss2GvdReader.IsStationDir(directory) ? Path.GetDirectoryName(directory)! : directory;
                var found = Iniss2GvdReader.FindStations(grafikon) ?? throw new FormatException("not INISS2");
                loaded = Iniss2GvdReader.ReadMany(StationSelector.Of(stations).Select(found, new List<string>()).Select(station => station.Directory).ToList());
            }
            else
            {
                loaded = Iniss2GvdReader.IsStationDir(directory)
                    ? Iniss2GvdReader.ReadMany([directory])
                    : new GvdStations(GvdLightReader.Read(directory));
            }

            Engine?.Dispose();
            Engine = null;
            Stations = loaded;
            GvdDirectory = directory;
            return null;
        }
        catch (Exception e) when (e is IOException or FormatException or InvalidOperationException or ArgumentException)
        {
            return e.Message;
        }
    }

    public SimulationOptions CreateOptions() => new()
    {
        Seed = 5,
        TimeFactor = Speed,
        DelayReasons = DelayReasons.Where(reason => reason.Usable).Select(reason => reason.Number).ToList(),
        ExcludedTrackKeys = new HashSet<string>(Excluded, StringComparer.OrdinalIgnoreCase)
    };

    public string? Plan(DateTime day, DateTime from, SimulationOptions options, Action<IReadOnlyList<TrainRun>, PlanEditContext>? prepare)
    {
        Engine?.Dispose();
        Engine = new SimulationEngine(Stations!, options);
        Engine.EventDue += (_, e) =>
        {
            var wire = GtnEncoder.Encode(e.Message);
            if (!SendToIniss)
            {
                Journal.AddEvent(JournalKind.Logged, e.SimEvent, wire);
            }
            else if (!Connected)
            {
                Journal.AddEvent(JournalKind.Failed, e.SimEvent, wire, "Not connected to INISS.");
            }
            else
            {
                lock (Sent)
                    Sent.Add(wire);
                SentCount++;
                Journal.AddEvent(JournalKind.Sent, e.SimEvent, wire);
            }
        };
        Engine.PlanDay(day, from, prepare);
        SentCount = 0;
        _responses.Clear();
        return null;
    }

    public void Start() => Engine?.Start();

    public void Pause() => Engine?.Pause();

    public void Stop() => Engine?.Stop();

    public void JumpTo(DateTime time) => Engine?.JumpTo(time);

    public int SetSpeed(int speed)
    {
        Speed = new[] { 1, 2, 5, 10, 30, 60, 120, 240, 600 }.First(candidate => candidate >= speed);
        Engine?.SetTimeFactor(Speed);
        return Speed;
    }

    public string? Send(string text)
    {
        if (!Connected)
        {
            Journal.AddManual(text, null, "Not connected to INISS.");
            return "Not connected to INISS.";
        }

        lock (Sent)
            Sent.Add(text);
        SentCount++;
        Journal.AddManual(text, Stations?.First.StationId);
        return null;
    }

    public void Dispose() => Engine?.Dispose();
}
