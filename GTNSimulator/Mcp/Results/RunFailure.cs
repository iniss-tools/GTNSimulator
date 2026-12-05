using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Jazda, ktora sa zmenit nedala.
/// </summary>
internal sealed record RunFailure(
    [property: Description("Train number.")] string Train,
    [property: Description("Station number.")] int Station,
    [property: Description("Error key, e.g. finished, arrivalSent.")] string Error,
    [property: Description("Why.")] string Reason);
