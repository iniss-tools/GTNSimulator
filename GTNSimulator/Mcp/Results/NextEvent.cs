using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Najblizsia cakajuca udalost.
/// </summary>
internal sealed record NextEvent(
    [property: Description("Virtual time of the event.")] DateTime Time,
    [property: Description("entryRoute, delayReason, arrival, exitRoute or departure.")] string Event,
    [property: Description("Train number.")] string Train,
    [property: Description("Station number.")] int Station);
