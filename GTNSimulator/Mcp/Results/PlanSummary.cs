using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Naplanovany den a beh simulacie.
/// </summary>
internal sealed record PlanSummary(
    [property: Description("Simulated day.")] DateOnly Day,
    [property: Description("Start of the simulation; earlier events were skipped.")] DateTime PlannedFrom,
    [property: Description("Current virtual time of the simulation.")] DateTime VirtualTime,
    [property: Description("Virtual time runs and events are sent when due.")] bool Running,
    [property: Description("Virtual time the run pauses at by itself - the end of a replayed section; null = no end.")] DateTime? Until,
    [property: Description("Time factor: virtual seconds per real second.")] int Speed,
    [property: Description("Seed of the random model; the same seed, day and settings give the same plan.")] int Seed,
    [property: Description("Train runs in the plan.")] int Runs,
    [property: Description("Runs changed by the user or an agent against what the model drew.")] int ChangedRuns,
    [property: Description("Events sent or skipped.")] int EventsDone,
    [property: Description("All events of the day.")] int EventsTotal,
    [property: Description("Next pending event; null = the day is done.")] NextEvent? Next,
    [property: Description("Train numbers left out of the plan because several timetable records with the number run that day.")] IReadOnlyList<string> SkippedDuplicates,
    [property: Description("Buses left out of the plan - INISS does not pair them with GTN messages.")] IReadOnlyList<string> SkippedBuses);
