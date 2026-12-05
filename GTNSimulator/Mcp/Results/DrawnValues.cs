using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Hodnoty jazdy, ktore vylosoval model.
/// </summary>
internal sealed record DrawnValues(
    [property: Description("Arrival delay in minutes.")] double ArrivalDelay,
    [property: Description("Departure delay in minutes.")] double DepartureDelay,
    [property: Description("Track.")] string Track,
    [property: Description("Where the track came from.")] string TrackSource,
    [property: Description("Delay reason; 0 = none.")] int DelayReason);
