using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using GTNSimulator.Data;
using GTNSimulator.Headless.Report;
using GTNSimulator.Monitor;
using GTNSimulator.Net;
using GTNSimulator.Properties;
using GTNSimulator.Simulation;
using GTNSimulator.Tools;
using GTNSimulator.XML;
using Serilog;
using StationSimulator.Contracts.Recordings;

namespace GTNSimulator.Headless;

/// <summary>
///     Regresný beh bez okna: overí prístup do StationSimulatora, načíta grafikon a naplánuje deň (losovanie po vlakoch,
///     alebo podľa scenára), pripojí sa k INISSu, odohrá nábeh, spustí záznam komunikácie tabúľ, odohrá úsek dňa, nechá
///     INISS dopísať tabule, záznam zastaví a porovná ho so základom (tabule aj hlásenia ústrední a rozhlasu vzdialeného
///     INISSu). Čo sa nezadalo, doplní z poznámky základu
///     (<see cref="RunNote" />). Objekt je na jeden beh.
/// </summary>
public sealed class HeadlessRun
{
    /// <summary>
    ///     Predvolený nábeh pred záznamom [min].
    /// </summary>
    public const int DefaultWarmup = 30;

    /// <summary>
    ///     Predvolený dobeh po konci úseku [s].
    /// </summary>
    public const int DefaultSettle = 10;

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);

    private readonly GTNSimulatorConfig _config;
    private readonly TextWriter _out;
    private readonly TextWriter _err;
    private readonly Func<Uri, string?, IStationSimulatorApi> _connect;
    private readonly List<string> _warnings = [];
    // texty z vlakna casovaca simulacie - vypisuje ich hlavna slucka
    private readonly ConcurrentQueue<string> _pending = new();
    private volatile string? _sendError;
    private int _sent;
    private int _rejected;
    private RunNote? _note;

    /// <summary>
    ///     Pripraví beh.
    /// </summary>
    /// <param name="config">Nastavenia programu - model náhody, vylúčené koľaje, INISS, StationSimulator.</param>
    /// <param name="output">Priebeh a výsledok.</param>
    /// <param name="error">Chyby a upozornenia.</param>
    /// <param name="connect">Klient StationSimulatora pre adresu a prístupový kľúč.</param>
    public HeadlessRun(GTNSimulatorConfig config, TextWriter output, TextWriter error, Func<Uri, string?, IStationSimulatorApi> connect)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _out = output ?? throw new ArgumentNullException(nameof(output));
        _err = error ?? throw new ArgumentNullException(nameof(error));
        _connect = connect ?? throw new ArgumentNullException(nameof(connect));
    }

    /// <summary>
    ///     Ako často sa vypíše priebeh (reálny čas).
    /// </summary>
    public TimeSpan ProgressInterval { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    ///     Odohrá beh a vypíše výsledok, pri <c>--report</c> ho aj zapíše do súboru.
    /// </summary>
    /// <param name="args">Argumenty.</param>
    /// <param name="cancel">Prerušenie obsluhou (Ctrl+C) - záznam sa zastaví, beh skončí chybou.</param>
    /// <returns>Výsledok s návratovým kódom.</returns>
    public async Task<RegressionReport> RunAsync(HeadlessArgs args, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(args);

        RegressionReport report;
        try
        {
            report = await RunCoreAsync(args, cancel).ConfigureAwait(false);
            WriteReport(report);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Log.Warning("Regresny beh preruseny");
            report = Failed(Resources.Cli_Cancelled);
        }
        catch (Exception e) when (e is HeadlessException or StationSimulatorException)
        {
            Log.Error("Regresny beh zlyhal: {Error}", e.Message);
            report = Failed(e.Message);
        }

        // vysledok, ktory sa nezapisal, by skript povazoval za uspech
        if (args.Report is { } path && SaveReport(report, path) is { } error && report.Result != RegressionResult.Failed)
            report = report with { Result = RegressionResult.Failed, Error = error };

        return report;
    }

    private async Task<RegressionReport> RunCoreAsync(HeadlessArgs args, CancellationToken cancel)
    {
        if (args.Errors.Count > 0)
            throw new HeadlessException(Texts.F(Resources.Cli_ArgsErrors, string.Join(Environment.NewLine, args.Errors)));

        var url = args.Record ?? StationSimulatorClient.ParseUrl(_config.StationSimulator.WebUrl)
            ?? throw new HeadlessException(Texts.F(Resources.Cli_BadSimulatorUrl, _config.StationSimulator.WebUrl));

        var api = _connect(url, _config.StationSimulator.EffectiveKey());
        try
        {
            return await RunWithSimulatorAsync(args, api, cancel).ConfigureAwait(false);
        }
        finally
        {
            (api as IDisposable)?.Dispose();
        }
    }

    private async Task<RegressionReport> RunWithSimulatorAsync(HeadlessArgs args, IStationSimulatorApi api, CancellationToken cancel)
    {
        var baseline = await CheckSimulatorAsync(api, args.Compare, cancel).ConfigureAwait(false);
        var baseNote = baseline is null ? null : RunNote.TryParse(baseline.Note);
        if (baseline is not null && baseNote is null)
            Warn(Texts.F(Resources.Cli_BaselineNoNote, baseline.Name));

        var common = args.Common;
        var scenarioPath = common.Scenario ?? baseNote?.Scenario;
        var scenario = scenarioPath is null ? null : ReadScenario(scenarioPath);

        var gvd = common.Gvd ?? baseNote?.Gvd ?? throw new HeadlessException(Resources.Cli_NoGvd);
        if (!Directory.Exists(gvd))
            throw new HeadlessException(Texts.F(Resources.Args_GvdMissing, gvd));

        var day = common.Day ?? baseNote?.Day ?? scenario?.Day ?? DateOnly.FromDateTime(DateTime.Today);
        var from = common.From ?? baseNote?.From ?? scenario?.From ?? TimeOnly.MinValue;
        var until = common.Until ?? baseNote?.Until;
        if (until is { } end && end <= from)
            throw new HeadlessException(Texts.F(Resources.Args_UntilBeforeFrom, end, from));

        var seed = common.Seed ?? baseNote?.Seed ?? scenario?.Seed ?? _config.Simulation.Seed;
        var speed = common.Speed ?? baseNote?.Speed ?? 1;
        var warmup = args.Warmup ?? baseNote?.Warmup ?? DefaultWarmup;
        var settle = TimeSpan.FromSeconds(args.Settle ?? DefaultSettle);

        var selector = common.Stations
                       ?? (baseNote?.Stations is { Count: > 0 } noted ? StationSelector.Of(noted) : null)
                       ?? (scenario?.StationIds is { Count: > 0 } ids ? StationSelector.Of(ids) : null);
        var (stations, project) = LoadStations(gvd, selector, common.Stations is not null);

        if (speed > 1)
            Warn(Texts.F(Resources.Cli_SpeedWarning, speed));

        var options = Options(stations, project, scenario, seed, speed);
        var dayStart = day.ToDateTime(TimeOnly.MinValue);
        var fromTime = day.ToDateTime(from);
        DateTime? untilTime = until is { } last ? day.ToDateTime(last) : null;
        var planStart = fromTime - TimeSpan.FromMinutes(warmup);
        if (planStart < dayStart)
            planStart = dayStart;

        using var engine = new SimulationEngine(stations, options);
        Plan(engine, dayStart, planStart, scenario);

        _note = new RunNote
        {
            Gvd = Path.GetFullPath(gvd),
            Stations = stations.IsIniss2 ? stations.Select(station => station.StationId).ToList() : null,
            Scenario = scenarioPath is null ? null : Path.GetFullPath(scenarioPath),
            Day = day,
            From = from,
            Until = until,
            Seed = seed,
            Speed = speed,
            Warmup = (int)(fromTime - planStart).TotalMinutes,
            TimetableHash = PlanFingerprint.Timetable(engine.Runs!),
            PlanHash = PlanFingerprint.Plan(engine.Runs!),
            App = AppVersion()
        };

        _out.WriteLine(RegressionReportWriter.Describe(_note));
        if (baseNote is not null)
            WarnDifferences(baseline!.Name, baseNote, _note);

        Log.Information("Regresny beh: {Gvd} {Day:yyyy-MM-dd} {From}-{Until}, seed {Seed}, {Speed}x, zaklad {Baseline}", _note.Gvd, day, from,
            until, seed, speed, baseline?.Name);

        using var client = Connect(common, stations);
        engine.EventDue += (_, e) => Send(client, e);
        var gtnLog = _config.Connection.WatchGtnLog ? GtnLogTail.Create(_config.Connection.GtnLog, stations, project) : null;

        if (planStart < fromTime)
        {
            _out.WriteLine(Texts.F(Resources.Cli_Warmup, planStart, fromTime));
            await PlayAsync(engine, fromTime, gtnLog, cancel).ConfigureAwait(false);
        }

        var recording = await RecordAsync(api, engine, untilTime, settle, gtnLog, cancel).ConfigureAwait(false);

        var plan = PlanMatchOf(baseNote, _note);
        if (baseline is null)
            return Report(RegressionResult.Recorded, recording, null, null, plan, (0, []), (0, []));

        _out.WriteLine(Texts.F(Resources.Cli_Comparing, baseline.Name));
        var comparison = await api.CompareAsync(baseline.Name, recording, cancel).ConfigureAwait(false);
        var baseSide = baseNote is null ? (fromTime, speed) : (baseNote.Day.ToDateTime(baseNote.From), (double)baseNote.Speed);
        var boards = RegressionReportWriter.Boards(comparison, baseSide, (fromTime, speed));
        var announcements = RegressionReportWriter.Announcements(comparison, baseSide, (fromTime, speed));
        var result = boards.Count == 0 && announcements.Count == 0 ? RegressionResult.Same : RegressionResult.Different;

        return Report(result, recording, baseline.Name, StationSimulatorClient.CompareUrl(api.BaseUri, baseline.Name, recording), plan,
            (comparison.Boards.Count, boards), (comparison.Announcements.Count, announcements));
    }

    #region StationSimulator

    /// <summary>
    ///     Overí prístup kľúča, že simulátor nič nenahráva ani neprehráva a že základ existuje.
    /// </summary>
    /// <returns>Základný záznam, alebo <see langword="null" />, ak sa neporovnáva.</returns>
    private async Task<RecordingInfoDto?> CheckSimulatorAsync(IStationSimulatorApi api, string? compare, CancellationToken cancel)
    {
        _out.WriteLine(Texts.F(Resources.Cli_Checking, api.BaseUri));

        var me = await api.GetMeAsync(cancel).ConfigureAwait(false);
        if (me is { LoginRequired: true })
        {
            if (!me.Authenticated)
                throw new HeadlessException(Texts.F(Resources.Sim_KeyMissing, api.BaseUri, StationSimulatorSettings.KeyVariable));

            var missing = new[] { StationSimulatorClient.RecordingsPermission, StationSimulatorClient.ViewPermission }
                .Where(permission => !me.Permissions.Contains(permission, StringComparer.Ordinal)).ToList();
            if (missing.Count > 0)
                throw new HeadlessException(Texts.F(Resources.Sim_Forbidden, api.BaseUri, string.Join(", ", missing)));
        }

        var recordings = await api.GetRecordingsAsync(cancel).ConfigureAwait(false);
        if (recordings.Recorder.Recording)
            throw new HeadlessException(Texts.F(Resources.Cli_RecorderBusy, recordings.Recorder.Name));
        if (recordings.Replay is { State: ReplayState.Running or ReplayState.Paused } replay)
            throw new HeadlessException(Texts.F(Resources.Cli_ReplayBusy, replay.Name));

        if (compare is null)
            return null;

        return recordings.Items.FirstOrDefault(item => string.Equals(item.Name, compare, StringComparison.Ordinal))
               ?? recordings.Items.FirstOrDefault(item => string.Equals(item.Name, compare, StringComparison.OrdinalIgnoreCase))
               ?? throw new HeadlessException(Texts.F(Resources.Cli_BaselineMissing, compare));
    }

    /// <summary>
    ///     Spustí záznam, odohrá úsek dňa a dobeh a záznam zastaví - aj pri chybe a prerušení.
    /// </summary>
    /// <returns>Názov nového záznamu.</returns>
    private async Task<string> RecordAsync(IStationSimulatorApi api, SimulationEngine engine, DateTime? until, TimeSpan settle,
        GtnLogTail? gtnLog, CancellationToken cancel)
    {
        var started = await api.StartRecordingAsync(_note!.Format(Title(engine.Stations)), cancel).ConfigureAwait(false);
        var recording = started.Name ?? throw new HeadlessException(Texts.F(Resources.Sim_BadResponse, api.BaseUri));
        _out.WriteLine(Texts.F(Resources.Cli_RecordingStarted, recording));

        var stopped = false;
        try
        {
            await PlayAsync(engine, until, gtnLog, cancel).ConfigureAwait(false);

            if (settle > TimeSpan.Zero)
            {
                _out.WriteLine(Texts.F(Resources.Cli_Settling, settle.TotalSeconds));
                await WaitAsync(settle, gtnLog, cancel).ConfigureAwait(false);
            }

            var status = await api.StopRecordingAsync(cancel).ConfigureAwait(false);
            stopped = true;
            _out.WriteLine(Texts.F(Resources.Cli_RecordingStopped, recording));

            if (status.Entries == 0)
                Warn(Texts.F(Resources.Cli_RecordingEmpty, recording));
        }
        finally
        {
            if (!stopped)
                await StopQuietlyAsync(api, recording).ConfigureAwait(false);
        }

        return recording;
    }

    /// <summary>
    ///     Zastaví záznam po chybe alebo prerušení - chybu len vypíše, aby neprekryla pôvodnú.
    /// </summary>
    private async Task StopQuietlyAsync(IStationSimulatorApi api, string recording)
    {
        try
        {
            await api.StopRecordingAsync(CancellationToken.None).ConfigureAwait(false);
            _err.WriteLine(Texts.F(Resources.Cli_RecordingAborted, recording));
        }
        catch (StationSimulatorException e)
        {
            Log.Warning("Zaznam {Recording} sa nepodarilo zastavit: {Error}", recording, e.Message);
            _err.WriteLine(Texts.F(Resources.Cli_StopFailed, recording, e.Message));
        }
    }

    /// <summary>
    ///     Popis záznamu pred JSON v poznámke - stanica alebo grafikon INISS2 a počet staníc.
    /// </summary>
    private string Title(GvdStations stations)
    {
        var name = stations.IsMultiple
            ? $"{stations.Iniss2!.Group} ({stations.Count.ToString(CultureInfo.InvariantCulture)})"
            : stations.First.Info.ThisStation.Name;
        var until = _note!.Until?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? "24:00";

        return string.Create(CultureInfo.InvariantCulture,
            $"GTNSimulator {name} {_note.Day:yyyy-MM-dd} {_note.From:HH:mm}-{until}, seed {_note.Seed}, {_note.Speed}x");
    }

    #endregion

    #region Grafikon a plán

    private static DayScenario ReadScenario(string path)
    {
        try
        {
            return ScenarioFile.Read(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            throw new HeadlessException(Texts.F(Resources.Cli_ScenarioFailed, path, e.Message), e);
        }
    }

    /// <summary>
    ///     Stanice bez dialógu - výber z argumentov, základu alebo scenára, inak naposledy vybrané v okne programu.
    /// </summary>
    private (GvdStations Stations, string Project) LoadStations(string gvd, StationSelector? selector, bool explicitSelector)
    {
        var problems = new List<string>();
        GvdStations stations;
        string project;

        try
        {
            var resolved = StationResolver.Resolve(gvd, selector, _config.Stations.Remembered, problems);
            if (resolved is not { } found)
                throw new HeadlessException(string.Join(Environment.NewLine, problems));

            project = found.Project;
            stations = StationResolver.Load(found.Dirs);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException
                                      or ArgumentException or KeyNotFoundException)
        {
            Log.Error(e, "Grafikon {Directory} sa nepodarilo nacitat", gvd);
            throw new HeadlessException(Texts.F(Resources.Log_GvdLoadFailed, e.Message), e);
        }

        // nenajdene stanice, ked sa ine nasli
        problems.ForEach(Warn);

        if (explicitSelector && !stations.IsIniss2)
            throw new HeadlessException(Resources.Args_StationNotIniss2);

        _out.WriteLine(Texts.F(Resources.Cli_Loaded, project,
            string.Join(", ", stations.Select(station => $"{station.Info.ThisStation.Name} ({station.StationId.ToString(CultureInfo.InvariantCulture)})"))));

        return (stations, project);
    }

    /// <summary>
    ///     Nastavenia simulácie - z nastavení programu s losovaním po vlakoch, so scenárom podľa scenára.
    /// </summary>
    private SimulationOptions Options(GvdStations stations, string project, DayScenario? scenario, int seed, int speed)
    {
        Func<GvdData, ISet<string>> excluded = station => _config.ExcludedTracks.Get(station.StationId);

        var defaults = _config.Simulation.ToOptions(seed, speed, DelayReasons(stations, project), stations, excluded);
        // pridany alebo zruseny vlak nezmeni losovanie ostatnych - inak by kazda zmena grafikonu zmenila cely den
        defaults.PerTrainRandom = true;

        var options = scenario is null ? defaults : scenario.ToOptions(stations, defaults, excluded);
        options.Seed = seed;
        options.TimeFactor = speed;
        return options;
    }

    private List<int> DelayReasons(GvdStations stations, string project)
    {
        // server INISS2 spravu s dovodom meskania neprijima
        if (stations.IsIniss2)
            return [];

        try
        {
            return DelayReasonReader.ReadForGvd(project).Where(reason => reason.Usable).Select(reason => reason.Number).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException)
        {
            Warn(Texts.F(Resources.Log_ReasonsFailed, e.Message));
            return [];
        }
    }

    /// <summary>
    ///     Naplánuje deň so zmenami zo scenára. Záznam jadra (počty jázd a udalostí, vynechané vlaky) sa vypíše len
    ///     z plánovania - spustenie a pozastavenie hlási beh sám.
    /// </summary>
    private void Plan(SimulationEngine engine, DateTime day, DateTime start, DayScenario? scenario)
    {
        var failed = new List<(RunChange Change, PlanEditError Error)>();
        void OnLog(object? sender, string text) => _pending.Enqueue(text);

        engine.Log += OnLog;
        try
        {
            engine.PlanDay(day, start, scenario is null ? null : (runs, context) => failed.AddRange(scenario.Apply(runs, context)));
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            Log.Error(e, "Naplanovanie dna {Day:yyyy-MM-dd} zlyhalo", day);
            throw new HeadlessException(Texts.F(Resources.Log_PlanFailed, e.Message), e);
        }
        finally
        {
            engine.Log -= OnLog;
        }

        Flush(null);
        if (failed.Count > 0)
            Warn(Texts.F(Resources.Cli_ScenarioChangesFailed, string.Join(", ", failed.Select(item => item.Change.Train))));

        if (engine.Timeline!.Total == 0)
            throw new HeadlessException(Texts.F(Resources.Cli_NoTrains, day));
    }

    /// <summary>
    ///     Parametre, ktoré sa líšia od základu - porovnanie potom môže ukázať rozdiely, ktoré nespôsobila zmena INISSu.
    /// </summary>
    private void WarnDifferences(string baseline, RunNote before, RunNote now)
    {
        var differences = new List<string>();
        Compare("--day", before.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), now.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Compare("--from", Time(before.From), Time(now.From));
        Compare("--until", before.Until is { } a ? Time(a) : "-", now.Until is { } b ? Time(b) : "-");
        Compare("--seed", before.Seed.ToString(CultureInfo.InvariantCulture), now.Seed.ToString(CultureInfo.InvariantCulture));
        Compare("--speed", before.Speed.ToString(CultureInfo.InvariantCulture), now.Speed.ToString(CultureInfo.InvariantCulture));
        Compare("--warmup", before.Warmup.ToString(CultureInfo.InvariantCulture), now.Warmup.ToString(CultureInfo.InvariantCulture));

        if (differences.Count > 0)
            Warn(Texts.F(Resources.Cli_DiffersFromBaseline, baseline, string.Join(", ", differences)));

        void Compare(string name, string old, string current)
        {
            if (old != current)
                differences.Add($"{name} {old} -> {current}");
        }

        static string Time(TimeOnly time) => time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
    }

    private static PlanMatch PlanMatchOf(RunNote? baseline, RunNote current)
    {
        if (baseline?.TimetableHash is null || baseline.PlanHash is null)
            return PlanMatch.Unknown;

        if (baseline.TimetableHash != current.TimetableHash)
            return PlanMatch.TimetableDiffers;

        return baseline.PlanHash == current.PlanHash ? PlanMatch.Same : PlanMatch.PlanDiffers;
    }

    private static string AppVersion()
    {
        var version = typeof(HeadlessRun).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                      ?? typeof(HeadlessRun).Assembly.GetName().Version?.ToString() ?? "";
        // bez hash commitu - poznamka ma obmedzenu dlzku
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }

    #endregion

    #region Beh

    private GtnClient Connect(CommandLine common, GvdStations stations)
    {
        var host = (common.Host ?? _config.Connection.Host).Trim();
        var port = common.Port ?? stations.Iniss2?.GtnPort ?? _config.Connection.Port;

        var client = new GtnClient(host, port);
        try
        {
            client.Connect();
        }
        catch (Exception e) when (e is SocketException or IOException or ArgumentException)
        {
            client.Dispose();
            Log.Warning(e, "Pripojenie k INISS {Host}:{Port} zlyhalo", host, port);
            throw new HeadlessException(Texts.F(Resources.Log_ConnectFailed, host, port, e.Message), e);
        }

        Log.Information("Pripojene k INISS {Host}:{Port}", host, port);
        _out.WriteLine(Texts.F(Resources.Log_Connected, host, port));
        return client;
    }

    /// <summary>
    ///     Odošle správu udalosti - volá sa z vlákna časovača simulácie. Prvá chyba beh ukončí: bez spojenia s INISSom
    ///     by záznam nemal zmysel.
    /// </summary>
    private void Send(GtnClient client, SimEventDueEventArgs e)
    {
        if (_sendError is not null)
            return;

        try
        {
            client.Send(e.Message);
            Interlocked.Increment(ref _sent);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or InvalidOperationException)
        {
            Log.Warning(ex, "Spravu {Message} sa nepodarilo odoslat", e.Message);
            _sendError = ex.Message;
        }
    }

    /// <summary>
    ///     Pustí simuláciu po zadaný čas, bez neho do poslednej udalosti dňa, a pozastaví ju.
    /// </summary>
    private async Task PlayAsync(SimulationEngine engine, DateTime? until, GtnLogTail? gtnLog, CancellationToken cancel)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnReached(object? sender, EventArgs e) => reached.TrySetResult();

        engine.UntilReached += OnReached;
        try
        {
            engine.Until = until;
            engine.Start();

            var progress = Stopwatch.StartNew();
            while (!reached.Task.IsCompleted)
            {
                cancel.ThrowIfCancellationRequested();
                Flush(gtnLog);

                if (until is null && engine.NextEvent() is null)
                    break;

                if (progress.Elapsed >= ProgressInterval)
                {
                    var (done, total) = engine.Progress();
                    _out.WriteLine(Texts.F(Resources.Cli_Progress, engine.VirtualTime, done, total, Volatile.Read(ref _sent)));
                    progress.Restart();
                }

                await Task.WhenAny(reached.Task, Task.Delay(PollInterval, cancel)).ConfigureAwait(false);
            }
        }
        finally
        {
            engine.UntilReached -= OnReached;
            engine.Pause();
        }

        Flush(gtnLog);
        cancel.ThrowIfCancellationRequested();
    }

    /// <summary>
    ///     Počká reálny čas a medzitým číta odpovede INISSu.
    /// </summary>
    private async Task WaitAsync(TimeSpan time, GtnLogTail? gtnLog, CancellationToken cancel)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < time)
        {
            Flush(gtnLog);
            var left = time - watch.Elapsed;
            await Task.Delay(left < PollInterval ? left : PollInterval, cancel).ConfigureAwait(false);
        }

        Flush(gtnLog);
    }

    /// <summary>
    ///     Vypíše texty z vlákna simulácie a odmietnuté správy z GTN.LOG. Chyba odosielania beh ukončí.
    /// </summary>
    private void Flush(GtnLogTail? gtnLog)
    {
        while (_pending.TryDequeue(out var text))
            _out.WriteLine(text);

        if (gtnLog is not null)
        {
            foreach (var entry in gtnLog.Poll().Where(entry => !entry.Ok))
            {
                _rejected++;
                Warn(Texts.F(Resources.Log_InissRejectedOther, entry.Result, entry.Message));
            }
        }

        if (_sendError is { } error)
            throw new HeadlessException(Texts.F(Resources.Cli_SendFailed, error));
    }

    #endregion

    #region Výsledok

    private void Warn(string text)
    {
        _warnings.Add(text);
        _err.WriteLine(Texts.F(Resources.Cli_Warning, text));
    }

    /// <summary>
    ///     Výsledok s počtom porovnaných tabúľ a postupností hlásení a tými, ktoré sa líšia.
    /// </summary>
    private RegressionReport Report(RegressionResult result, string recording, string? baseline, string? url, PlanMatch plan,
        (int Count, IReadOnlyList<BoardReport> Different) boards, (int Count, IReadOnlyList<AnnouncementReport> Different) announcements)
    {
        Log.Information("Regresny beh skoncil: {Result}, zaznam {Recording}, zaklad {Baseline}, rozdielne tabule {Boards}/{Total}, " +
                        "rozdielne hlasenia {Announcements}/{AnnouncementTotal}", result, recording, baseline, boards.Different.Count, boards.Count,
            announcements.Different.Count, announcements.Count);

        return new RegressionReport
        {
            Result = result,
            Parameters = _note,
            Recording = recording,
            Baseline = baseline,
            CompareUrl = url,
            Plan = plan,
            Sent = Volatile.Read(ref _sent),
            Rejected = _rejected,
            BoardCount = boards.Count,
            Boards = boards.Different,
            AnnouncementCount = announcements.Count,
            Announcements = announcements.Different,
            Warnings = _warnings.ToList()
        };
    }

    private RegressionReport Failed(string error)
    {
        _err.WriteLine(Texts.F(Resources.Cli_Failed, error));

        return new RegressionReport
        {
            Result = RegressionResult.Failed,
            Error = error,
            Parameters = _note,
            Sent = Volatile.Read(ref _sent),
            Rejected = _rejected,
            Warnings = _warnings.ToList()
        };
    }

    private void WriteReport(RegressionReport report)
    {
        _out.WriteLine();
        RegressionReportWriter.WriteText(report, _out, RegressionReportWriter.ConsoleSteps);
    }

    /// <returns>Chyba zápisu, alebo <see langword="null" />.</returns>
    private string? SaveReport(RegressionReport report, string path)
    {
        try
        {
            RegressionReportWriter.Save(report, path);
            _out.WriteLine(Texts.F(Resources.Cli_ReportSaved, path));
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Log.Error(e, "Vysledok sa nepodarilo zapisat do {File}", path);
            var error = Texts.F(Resources.Cli_ReportFailed, path, e.Message);
            _err.WriteLine(error);
            return error;
        }
    }

    #endregion
}
