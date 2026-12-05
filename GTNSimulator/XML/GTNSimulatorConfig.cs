using System.Xml.Serialization;
using ToolsCore.XML;

namespace GTNSimulator.XML;

/// <summary>
///     Nastavenia programu v <c>config.xml</c>.
/// </summary>
[XmlRoot("CONFIG")]
public record GTNSimulatorConfig : ConfigBase
{
    /// <summary>
    ///     Predvolené nastavenia.
    /// </summary>
    public GTNSimulatorConfig()
    {
    }

    /// <summary>
    ///     Kópia nastavení (okno Nastavenia programu) - vnorené časti sa nesmú zdieľať s pôvodnými.
    /// </summary>
    protected GTNSimulatorConfig(GTNSimulatorConfig original) : base(original)
    {
        Connection = original.Connection with { };
        Simulation = original.Simulation with { };
        ExcludedTracks = original.ExcludedTracks.Clone();
        Stations = original.Stations.Clone();
        View = original.View with { };
        McpServer = (GtnMcpSettings)original.McpServer.Clone();
        StationSimulator = original.StationSimulator with { };
    }

    /// <summary>
    ///     Spojenie s INISSom.
    /// </summary>
    [XmlElement("Connection")]
    public ConnectionSettings Connection { get; set; } = new();

    /// <summary>
    ///     Model náhody a beh simulácie.
    /// </summary>
    [XmlElement("Simulation")]
    public SimulationSettings Simulation { get; set; } = new();

    /// <summary>
    ///     Koľaje vylúčené z prideľovania, pre každú stanicu zvlášť.
    /// </summary>
    [XmlElement("ExcludedTracks")]
    public ExcludedTracks ExcludedTracks { get; set; } = new();

    /// <summary>
    ///     Naposledy vybrané stanice každého grafikonu INISS2.
    /// </summary>
    [XmlElement("Stations")]
    public StationSelections Stations { get; set; } = new();

    /// <summary>
    ///     Zobrazenie hlavného okna.
    /// </summary>
    [XmlElement("View")]
    public ViewSettings View { get; set; } = new();

    /// <summary>
    ///     Server MCP pre agentov.
    /// </summary>
    [XmlElement("McpServer")]
    public GtnMcpSettings McpServer { get; set; } = new();

    /// <summary>
    ///     StationSimulator, ktorý nahráva a porovnáva tabule pri regresnom behu.
    /// </summary>
    [XmlElement("StationSimulator")]
    public StationSimulatorSettings StationSimulator { get; set; } = new();

    /// <inheritdoc />
    public override string LinkAppSettingsGuide => "https://iniss-tools.fvat.sk/docs/gtnsimulator/nastavenia-programu/";
}
