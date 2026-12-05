using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok wait_for_messages.
/// </summary>
internal sealed record MessageWait(
    [property: Description("Nothing matching arrived in time.")] bool TimedOut,
    [property: Description("Sequence of the newest record - pass as after to the next wait.")] long Last,
    [property: Description("Virtual time of the simulation when the wait ended; null = no day planned.")] DateTime? VirtualTime,
    [property: Description("Matching records after the given sequence, oldest first.")] IReadOnlyList<MessageItem> Messages);
