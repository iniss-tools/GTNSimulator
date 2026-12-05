using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok list_trains.
/// </summary>
internal sealed record TrainList(
    [property: Description("Trains matching the filter.")] int Total,
    IReadOnlyList<TrainItem> Trains);
