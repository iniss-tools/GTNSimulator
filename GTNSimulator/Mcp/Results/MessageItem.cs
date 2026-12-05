using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Zaznam dennika sprav.
/// </summary>
internal sealed record MessageItem(
    [property: Description("Order of the record.")] long Sequence,
    [property: Description("When the record was made (computer clock).")] DateTime Time,
    [property: Description("sent (plan event sent to INISS), logged (plan event not sent - sending to INISS is off), failed (not sent: no connection or an error), manual (manual message sent) or response (INISS's result from GTN.LOG).")] string Kind,
    [property: Description("GTN message text.")] string Message,
    [property: Description("Station number, when it is a simulated station.")] int? Station,
    [property: Description("Train number in the message.")] string? Train,
    [property: Description("Plan event the message came from.")] string? Event,
    [property: Description("Response: what INISS did (OK, delay ... / train ... not found ...); failed: why it was not sent.")] string? Result,
    [property: Description("Response: INISS accepted the message and paired it with a train.")] bool? Ok,
    [property: Description("Response: sequence of the sent message it belongs to.")] long? ReplyTo,
    [property: Description("Response: time by the INISS clock.")] DateTime? Logged);
