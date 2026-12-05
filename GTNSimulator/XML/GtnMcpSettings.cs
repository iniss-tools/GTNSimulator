using ToolsCore.Mcp;

namespace GTNSimulator.XML;

/// <summary>
///     Server MCP pre agentov (Claude Code, VS Code) - beží v simulátore na tomto počítači a pristupuje sa k nemu kľúčom.
///     Port a začiatok kľúča sa líšia od GVDEditora a GVXEditora, programy môžu bežať naraz.
/// </summary>
public sealed class GtnMcpSettings() : McpSettings("GTNSimulator", "gtnsimulator", Prefix, DefaultServerPort)
{
    /// <summary>
    ///     Predvolený port servera.
    /// </summary>
    public const int DefaultServerPort = 5492;

    /// <summary>
    ///     Začiatok kľúča - odlíši ho od kľúčov GVDEditora (<c>gvd_</c>) a GVXEditora (<c>gvx_</c>).
    /// </summary>
    public const string Prefix = "gtn_";
}
