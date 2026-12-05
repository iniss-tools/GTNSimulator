using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Dovod meskania zo zvukovej banky.
/// </summary>
internal sealed record ReasonInfo(
    [property: Description("Number in message 0805 (01-99).")] int Number,
    [property: Description("Sound key.")] string Key,
    [property: Description("Text of the reason.")] string Text,
    [property: Description("INISS can announce it; the model only draws usable reasons.")] bool Usable);
