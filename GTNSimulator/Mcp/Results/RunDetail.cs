using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok get_run.
/// </summary>
internal sealed record RunDetail(
    RunItem Run,
    [property: Description("Values the model drew; revert_run returns to them.")] DrawnValues Drawn,
    [property: Description("The train holds its track from (entry route).")] DateTime OccupiedFrom,
    [property: Description("The train holds its track until (departure plus margin).")] DateTime OccupiedTo,
    [property: Description("Run of the train in the previous simulated station of its route.")] RunLink? Previous,
    [property: Description("Run of the train in the next simulated station; delay changes carry over to it.")] RunLink? Next,
    [property: Description("Events of the run in time order, sent, skipped and pending.")] IReadOnlyList<EventInfo> Events,
    [property: Description("Other trains that hold the same track at the same time.")] IReadOnlyList<string> Conflicts);
