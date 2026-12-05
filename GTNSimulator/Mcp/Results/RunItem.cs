using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Jazda vlaku stanicou v naplanovany den.
/// </summary>
internal sealed record RunItem(
    [property: Description("Train number in the timetable - the train parameter of other tools.")] string Train,
    [property: Description("Number in arrival messages.")] string ArrivalNumber,
    [property: Description("Number in departure messages.")] string DepartureNumber,
    [property: Description("Station number.")] int Station,
    [property: Description("Train type key.")] string Type,
    [property: Description("Train name.")] string Name,
    [property: Description("Arrival by the timetable; null = the train starts here.")] DateTime? PlannedArrival,
    [property: Description("Departure by the timetable; null = the train ends here.")] DateTime? PlannedDeparture,
    [property: Description("Arrival delay in minutes; negative = early.")] double ArrivalDelay,
    [property: Description("Departure delay in minutes.")] double DepartureDelay,
    [property: Description("Track the train is put on.")] string Track,
    [property: Description("timetable, changed (random change or the timetable track was busy), assigned (no track in the timetable), conflict (no free track, shares it) or manual.")] string TrackSource,
    [property: Description("Delay reason number sent in 0805; 0 = none.")] int DelayReason,
    [property: Description("No messages are sent about the train.")] bool Suppressed,
    [property: Description("Changed against what the model drew.")] bool Changed,
    [property: Description("The run has finished at the station (last event sent or skipped).")] bool Finished,
    [property: Description("Next pending event; null = none.")] string? NextEvent,
    [property: Description("Virtual time of the next pending event.")] DateTime? NextTime,
    [property: Description("Last result INISS wrote to GTN.LOG for a message of the run, e.g. 'OK, delay 3 min., track 2'.")] string? Response,
    [property: Description("INISS accepted the last message and paired it with a train.")] bool? ResponseOk);
