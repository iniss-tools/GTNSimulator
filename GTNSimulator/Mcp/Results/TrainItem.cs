using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vlak z grafikonu stanice.
/// </summary>
internal sealed record TrainItem(
    [property: Description("Station number.")] int Station,
    [property: Description("Train number in the timetable.")] string Number,
    [property: Description("Number in arrival messages (INISS2 may differ from the departure number).")] string ArrivalNumber,
    [property: Description("Number in departure messages.")] string DepartureNumber,
    [property: Description("Train type key.")] string Type,
    [property: Description("Train name.")] string Name,
    [property: Description("Origin station of the train.")] string? From,
    [property: Description("Arrival at the station; null = the train starts here.")] TimeOnly? Arrival,
    [property: Description("Departure from the station; null = the train ends here.")] TimeOnly? Departure,
    [property: Description("Destination station of the train.")] string? To,
    [property: Description("Track from the timetable; N = none.")] string Track,
    [property: Description("Date remark of the timetable.")] string Validity);
