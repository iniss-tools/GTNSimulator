using System.ComponentModel;

namespace GTNSimulator.Mcp.Results;

/// <summary>
///     Spojenie s INISSom a log rozhrania.
/// </summary>
internal sealed record ConnectionInfo(
    [property: Description("TCP connection to INISS is open.")] bool Connected,
    [property: Description("INISS computer.")] string Host,
    [property: Description("GTN port of INISS.")] int Port,
    [property: Description("Due events are sent to INISS; off = they are only written to the simulator log (the user switches it).")] bool SendToIniss,
    [property: Description("Messages sent since the day was planned.")] int Sent,
    [property: Description("GTN.LOG of INISS that is watched for INISS's results; null = not watched or not found.")] string? GtnLog,
    [property: Description("The watched log file exists (INISS writes it after the first message).")] bool GtnLogExists);
