using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok wait_for_time.
/// </summary>
internal sealed record TimeWait(
    [property: Description("Why the wait ended: reached = the virtual time reached 'time', paused = the run is not running (the end of the section "
                           + "set by until, paused or stopped), done = no pending events are left, timedOut = none of these in time.")]
    string Outcome,
    [property: Description("Simulator status when the wait ended.")] SimulatorStatus Status);
