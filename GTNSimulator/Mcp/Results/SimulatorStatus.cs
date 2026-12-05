using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok get_status.
/// </summary>
internal sealed record SimulatorStatus(
    [property: Description("Open timetable; null = none is open.")] GvdSummary? Gvd,
    [property: Description("Planned day; null = no day is planned.")] PlanSummary? Plan,
    ConnectionInfo Connection,
    [property: Description("Sequence of the last message record - the after parameter of get_messages and wait_for_messages to see only newer ones.")] long LastMessage);
