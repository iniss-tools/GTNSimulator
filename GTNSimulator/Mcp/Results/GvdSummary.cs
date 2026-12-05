using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Otvoreny grafikon.
/// </summary>
internal sealed record GvdSummary(
    [property: Description("Folder the simulator opened: INISS 3.39 timetable, INISS2 station or INISS2 timetable group.")] string Directory,
    [property: Description("iniss339 = INISS 3.39 (one station); iniss2 = INISS2 server (one or more stations of a timetable group).")] string System,
    [property: Description("INISS2 timetable group.")] string? Group,
    [property: Description("INISS2: GTN port of the server; null = the server has GTN off (INISS 3.39: null).")] int? GtnPort,
    [property: Description("First day of the timetable.")] DateOnly ValidFrom,
    [property: Description("Last day of the timetable.")] DateOnly ValidTo,
    [property: Description("Simulated stations.")] IReadOnlyList<StationSummary> Stations);
