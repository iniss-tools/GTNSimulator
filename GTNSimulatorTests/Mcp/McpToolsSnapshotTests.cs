using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTNSimulator.Mcp;
using ModelContextProtocol;
using ModelContextProtocol.Client;

namespace GTNSimulatorTests.Mcp;

/// <summary>
///     Snímka <c>mcp-tools.json</c> - zmena toho, čo model vidí (názvy, popisy, schémy, príznaky nástrojov a pokyny servera),
///     musí byť v diffe.
/// </summary>
public sealed partial class McpToolsTests
{
    /// <summary>
    ///     Premenná prostredia: <c>1</c> = snímku zapísať namiesto porovnania.
    /// </summary>
    private const string UpdateVariable = "GTNSIMULATOR_UPDATE_MCP";

    // snimku cita clovek - apostrofy a diakritika bez \uXXXX
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string SnapshotPath([CallerFilePath] string thisFile = "") => Path.Combine(Path.GetDirectoryName(thisFile)!, "mcp-tools.json");

    /// <summary>
    ///     Server s povolenými zmenami alebo bez nich: pokyny a všetky nástroje, ktoré klient vidí.
    /// </summary>
    private async Task<(string? Instructions, IList<McpClientTool> Tools)> ListTools(bool allowWrites)
    {
        using var server = new GtnMcpServer();
        using var host = new TestSimulatorHost();
        var settings = GtnMcpServerTests.Enabled(allowWrites);
        await server.ApplyAsync(new SimulatorAccess(host, null), settings);
        await using var client = await GtnMcpServerTests.Connect(server, settings, TestContext.CancellationToken);
        return (client.ServerInstructions, await client.ListToolsAsync(cancellationToken: TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task Nastroje_ZodpovedajuSnimke()
    {
        var (readOnlyInstructions, _) = await ListTools(false);
        var (instructions, tools) = await ListTools(true);
        var document = new JsonObject
        {
            ["instructions"] = instructions,
            ["instructionsWithoutChanges"] = readOnlyInstructions,
            ["tools"] = new JsonArray(tools.OrderBy(t => t.Name, StringComparer.Ordinal)
                .Select(t => JsonSerializer.SerializeToNode(t.ProtocolTool, McpJsonUtilities.DefaultOptions)).ToArray())
        };

        var path = SnapshotPath();
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            await File.WriteAllTextAsync(path, document.ToJsonString(Indented).ReplaceLineEndings("\n") + "\n", TestContext.CancellationToken);
            return;
        }

        Assert.IsTrue(File.Exists(path), $"chýba {path}");
        var snapshot = JsonNode.Parse(await File.ReadAllTextAsync(path, TestContext.CancellationToken));
        Assert.IsTrue(JsonNode.DeepEquals(document, snapshot), $"Mcp/mcp-tools.json nezodpovedá serveru - spustite test s {UpdateVariable}=1");
    }
}
