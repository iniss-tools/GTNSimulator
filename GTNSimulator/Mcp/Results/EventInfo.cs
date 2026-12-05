using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Udalost jazdy.
/// </summary>
internal sealed record EventInfo(
    [property: Description("entryRoute (0804 flag 0), delayReason (0805), arrival (0802), exitRoute (0804 flag 1) or departure (0803).")] string Event,
    [property: Description("Time by the timetable.")] DateTime Planned,
    [property: Description("Time in the message; the difference to Planned is the delay INISS derives.")] DateTime Time,
    [property: Description("Track in the message.")] string Track,
    [property: Description("Reason number of a delayReason event.")] int? DelayReason,
    [property: Description("pending, emitted (sent to INISS or only logged) or skipped (before the start or jumped over).")] string State,
    [property: Description("Extra message after a plan change, e.g. a new route after a track change.")] bool Correction,
    [property: Description("GTN message text as it goes (or went) on the wire.")] string Message);
