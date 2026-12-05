using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok send_message.
/// </summary>
internal sealed record SendResult(
    [property: Description("Journal record of the message; wait_for_messages with after = sequence - 1 waits for INISS's response.")] long Sequence,
    [property: Description("Message text sent to INISS.")] string Message,
    [property: Description("The message read back as INISS reads it; null = INISS cannot read it.")] string? Decoded,
    [property: Description("Why INISS will reject the message, when known in advance.")] string? Warning);
