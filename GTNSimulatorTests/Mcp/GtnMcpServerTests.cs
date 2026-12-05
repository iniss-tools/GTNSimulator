using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;
using GTNSimulator.Mcp;
using GTNSimulator.XML;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace GTNSimulatorTests.Mcp;

/// <summary>
///     Server MCP v GTNSimulatore: len s kľúčom, len z tohto počítača, nástroje so zmenami len s povolením a bez
///     otvoreného grafikonu chyba s kódom.
/// </summary>
[TestClass]
public sealed class GtnMcpServerTests
{
    public TestContext TestContext { get; set; } = null!;

    internal static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    internal static GtnMcpSettings Enabled(bool allowWrites = false) =>
        new() { Enabled = true, AllowWrites = allowWrites, Port = FreePort(), Key = new GtnMcpSettings().CreateKey() };

    internal static async Task<McpClient> Connect(GtnMcpServer server, GtnMcpSettings settings, CancellationToken cancellation)
    {
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(server.Address!),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + settings.Key }
        });
        return await McpClient.CreateAsync(transport, cancellationToken: cancellation);
    }

    private async Task<HttpStatusCode> Initialize(string address, string? key, string? origin = null)
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, address)
        {
            Content = new StringContent(
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""",
                Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (key is not null)
            request.Headers.Authorization = new("Bearer", key);
        if (origin is not null)
            request.Headers.Add("Origin", origin);
        using var response = await http.SendAsync(request, TestContext.CancellationToken);
        return response.StatusCode;
    }

    [TestMethod]
    public async Task Server_LenSKlucomAZTohtoPocitaca()
    {
        using var server = new GtnMcpServer();
        using var host = new TestSimulatorHost();
        var settings = Enabled();
        await server.ApplyAsync(new SimulatorAccess(host, null), settings);
        var address = server.Address!;

        Assert.AreEqual(settings.Address, address);
        Assert.AreEqual($"http://127.0.0.1:{settings.Port}/mcp", address);
        Assert.AreEqual(HttpStatusCode.Unauthorized, await Initialize(address, null));
        Assert.AreEqual(HttpStatusCode.Unauthorized, await Initialize(address, "gtn_zly"));
        Assert.AreEqual(HttpStatusCode.Forbidden, await Initialize(address, settings.Key, "http://evil.example"));
        Assert.AreEqual(HttpStatusCode.OK, await Initialize(address, settings.Key));
    }

    [TestMethod]
    public async Task Server_BezGrafikonuChybaSKodom()
    {
        using var server = new GtnMcpServer();
        using var host = new TestSimulatorHost();
        var settings = Enabled();
        await server.ApplyAsync(new SimulatorAccess(host, null), settings);
        await using var client = await Connect(server, settings, TestContext.CancellationToken);

        var result = await client.CallToolAsync("list_trains", cancellationToken: TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        StringAssert.Contains(string.Join(" ", result.Content.OfType<TextContentBlock>().Select(c => c.Text)), "gvd.notOpen");
    }

    [TestMethod]
    public async Task Server_NastrojeSoZmenamiLenSPovolenim()
    {
        async Task<List<string>> Tools(bool allowWrites)
        {
            using var server = new GtnMcpServer();
            using var host = new TestSimulatorHost();
            var settings = Enabled(allowWrites);
            await server.ApplyAsync(new SimulatorAccess(host, null), settings);
            await using var client = await Connect(server, settings, TestContext.CancellationToken);
            StringAssert.Contains(client.ServerInstructions, allowWrites ? "discardChanges" : "Changes are made by the user");
            return (await client.ListToolsAsync(cancellationToken: TestContext.CancellationToken)).Select(t => t.Name).ToList();
        }

        var readOnly = await Tools(false);
        var writes = await Tools(true);

        CollectionAssert.Contains(readOnly, "get_run");
        CollectionAssert.Contains(readOnly, "wait_for_messages");
        CollectionAssert.DoesNotContain(readOnly, "send_message");
        CollectionAssert.DoesNotContain(readOnly, "plan_day");
        CollectionAssert.Contains(writes, "send_message");
        Assert.AreEqual(GtnMcpServer.ToolMethods().Count, writes.Count);
        Assert.AreEqual(GtnMcpServer.ToolMethods().Count(GtnMcpServer.IsReadOnly), readOnly.Count);
    }

    [TestMethod]
    public async Task Server_ObsadenyPortJeChybaStavu()
    {
        var port = FreePort();
        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        using var server = new GtnMcpServer();
        using var host = new TestSimulatorHost();
        var settings = Enabled();
        settings.Port = port;

        await server.ApplyAsync(new SimulatorAccess(host, null), settings);

        // simulator bezi dalej - chyba je v stave servera
        Assert.IsNull(server.Address);
        Assert.IsNotNull(server.Error);
    }

    [TestMethod]
    public void Nastavenie_KlucSifrovanyVConfigu()
    {
        var settings = new GtnMcpSettings { Enabled = true, AllowWrites = true };
        var key = settings.EnsureKey();
        var serializer = new XmlSerializer(typeof(GtnMcpSettings));
        using var writer = new StringWriter();
        serializer.Serialize(writer, settings);
        using var reader = XmlReader.Create(new StringReader(writer.ToString()),
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var read = (GtnMcpSettings)serializer.Deserialize(reader)!;

        StringAssert.StartsWith(key, GtnMcpSettings.Prefix);
        Assert.DoesNotContain(key, writer.ToString(), "kluc nie je v configu citatelny");
        Assert.AreEqual(key, read.Key);
        Assert.IsTrue(read.SameAs(settings));
        Assert.AreEqual($"http://127.0.0.1:{GtnMcpSettings.DefaultServerPort}/mcp", read.Address);
        CollectionAssert.AreEquivalent(new[] { "Enabled", "AllowWrites", "Port", "Key" },
            XElement.Parse(writer.ToString()).Attributes().Where(a => !a.IsNamespaceDeclaration).Select(a => a.Name.LocalName).ToArray());
        // config programu nastavenie servera prenasa aj v kopii z okna nastaveni
        var config = new GTNSimulatorConfig { McpServer = settings };
        Assert.IsTrue((config with { }).McpServer.SameAs(settings));
        Assert.AreNotSame(settings, (config with { }).McpServer);
    }

    [TestMethod]
    public void Nastavenie_PredvoleneVypnuteBezZmien()
    {
        var settings = new GTNSimulatorConfig().McpServer;

        Assert.IsFalse(settings.Enabled);
        Assert.IsFalse(settings.AllowWrites);
        Assert.AreEqual(GtnMcpSettings.DefaultServerPort, settings.Port);
    }
}
