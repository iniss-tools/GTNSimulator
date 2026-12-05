using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Vysledok get_messages.
/// </summary>
internal sealed record MessageList(
    [property: Description("Sequence of the newest record in the journal.")] long Last,
    [property: Description("Pass as after to continue after the returned records.")] long Next,
    [property: Description("More matching records follow; call again with after = next.")] bool More,
    [property: Description("Matching records, oldest first.")] IReadOnlyList<MessageItem> Messages);
