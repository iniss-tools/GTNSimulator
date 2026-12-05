using GTNSimulator.Monitor;
using GTNSimulator.Simulation;
using ModelContextProtocol;

namespace GTNSimulator.Mcp;

/// <summary>
///     Hodnoty pre agenta: výčty ako explicitné kľúče (nie názvy z C#), meškanie v minútach a popisy chýb úprav plánu
///     anglicky.
/// </summary>
internal static class McpText
{
    /// <summary>
    ///     Kľúče udalostí plánu v poradí, v akom ich má jazda.
    /// </summary>
    public const string EventKeys = "entryRoute, delayReason, arrival, exitRoute, departure";

    /// <summary>
    ///     Meškanie v minútach (aj so sekundami ako desatinnou časťou).
    /// </summary>
    public static double Minutes(TimeSpan delay) => Math.Round(delay.TotalMinutes, 2);

    /// <summary>
    ///     Kľúč udalosti plánu.
    /// </summary>
    public static string Of(SimEventKind kind) => kind switch
    {
        SimEventKind.EntryRoute => "entryRoute",
        SimEventKind.DelayReason => "delayReason",
        SimEventKind.Arrival => "arrival",
        SimEventKind.ExitRoute => "exitRoute",
        SimEventKind.Departure => "departure",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    /// <summary>
    ///     Udalosť plánu podľa kľúča.
    /// </summary>
    public static SimEventKind EventKind(string key)
    {
        foreach (var kind in Enum.GetValues<SimEventKind>())
        {
            if (string.Equals(Of(kind), key.Trim(), StringComparison.OrdinalIgnoreCase))
                return kind;
        }

        throw new McpException($"event.unknown: Unknown event '{key}'; events: {EventKeys}.");
    }

    /// <summary>
    ///     Kľúč stavu udalosti.
    /// </summary>
    public static string Of(SimEventState state) => state switch
    {
        SimEventState.Pending => "pending",
        SimEventState.Emitted => "emitted",
        SimEventState.Skipped => "skipped",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, null)
    };

    /// <summary>
    ///     Kľúč pôvodu koľaje.
    /// </summary>
    public static string Of(TrackSource source) => source switch
    {
        TrackSource.Timetable => "timetable",
        TrackSource.Changed => "changed",
        TrackSource.Assigned => "assigned",
        TrackSource.Conflict => "conflict",
        TrackSource.Manual => "manual",
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null)
    };

    /// <summary>
    ///     Kľúč druhu záznamu denníka.
    /// </summary>
    public static string Of(JournalKind kind) => kind switch
    {
        JournalKind.Sent => "sent",
        JournalKind.Logged => "logged",
        JournalKind.Failed => "failed",
        JournalKind.Manual => "manual",
        JournalKind.Response => "response",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    /// <summary>
    ///     Kľúč chyby úpravy plánu (časť kódu chyby nástroja).
    /// </summary>
    public static string Of(PlanEditError error) => error switch
    {
        PlanEditError.None => "none",
        PlanEditError.Finished => "finished",
        PlanEditError.ArrivalSent => "arrivalSent",
        PlanEditError.NoArrival => "noArrival",
        PlanEditError.NoDeparture => "noDeparture",
        PlanEditError.DelayOutOfRange => "delayOutOfRange",
        PlanEditError.DepartureTooEarly => "departureTooEarly",
        PlanEditError.TrackUnusable => "trackUnusable",
        PlanEditError.ReasonOutOfRange => "reasonOutOfRange",
        PlanEditError.NotPending => "notPending",
        PlanEditError.StandingOnTrack => "standingOnTrack",
        PlanEditError.NoFreeTrack => "noFreeTrack",
        PlanEditError.BeforePrevious => "beforePrevious",
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null)
    };

    /// <summary>
    ///     Prečo sa úprava plánu nedala urobiť.
    /// </summary>
    public static string Describe(PlanEditError error) => error switch
    {
        PlanEditError.None => "the change was made.",
        PlanEditError.Finished => "the run has finished at the station (it departed, or a terminating train arrived); it cannot change any more.",
        PlanEditError.ArrivalSent => "the arrival was already reported to INISS; change the departure delay instead.",
        PlanEditError.NoArrival => "an originating train has no arrival.",
        PlanEditError.NoDeparture => "a terminating train has no departure.",
        PlanEditError.DelayOutOfRange => "the delay is outside the range INISS accepts (at most 60 minutes early, at most 17 hours late).",
        PlanEditError.DepartureTooEarly => "the train would leave less than one minute after it arrives.",
        PlanEditError.TrackUnusable => "the track cannot be reported in a GTN message (no track name or the key is too long).",
        PlanEditError.ReasonOutOfRange => "the delay reason must be 0 to 99.",
        PlanEditError.NotPending => "the event is not pending - it was already sent or skipped, the run has no such event or messages about the train are suppressed.",
        PlanEditError.StandingOnTrack => "the train already stands on the track; it is not moved.",
        PlanEditError.NoFreeTrack => "no other track is free while the train occupies it.",
        PlanEditError.BeforePrevious => "the train would arrive before it leaves the previous simulated station of its route.",
        _ => error.ToString()
    };
}
