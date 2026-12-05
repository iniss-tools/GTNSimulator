using System.Text.Json;
using GTNSimulator.Data;
using GTNSimulator.Gtn;
using GTNSimulator.Mcp;
using GTNSimulator.Monitor;
using GTNSimulator.Simulation;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace GTNSimulatorTests.Mcp;

/// <summary>
///     Každý nástroj cez server MCP nad testovacím grafikonom: výsledok zodpovedá schéme výstupu, ktorú dostane klient,
///     a nástroje robia to isté ako príkazy okna. Nový nástroj treba pridať do <see cref="KazdyNastroj_VysledokPodlaSchemy" />.
/// </summary>
[TestClass]
public sealed partial class McpToolsTests
{
    private const string Day = "2024-01-01";

    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    ///     Pripojený klient a schémy výstupu nástrojov; zaznamenáva volané nástroje.
    /// </summary>
    private sealed class Session(McpClient client, Dictionary<string, JsonElement?> schemas, TestContext test) : IAsyncDisposable
    {
        public HashSet<string> Called { get; } = [];

        public IReadOnlyCollection<string> Tools => schemas.Keys;

        public async Task<JsonElement> Call(string tool, Dictionary<string, object?>? arguments = null)
        {
            var result = await client.CallToolAsync(tool, arguments, cancellationToken: test.CancellationToken);
            Assert.IsFalse(result.IsError == true, $"{tool}: {Text(result)}");
            Called.Add(tool);
            var content = result.StructuredContent!.Value;
            var errors = OutputSchema.Validate(content, schemas[tool]!.Value);
            Assert.IsEmpty(errors, $"{tool}: {string.Join("; ", errors)}");
            return content;
        }

        /// <summary>
        ///     Chyba nástroja - text, ktorý dostane model.
        /// </summary>
        public async Task<string> Error(string tool, Dictionary<string, object?>? arguments = null)
        {
            var result = await client.CallToolAsync(tool, arguments, cancellationToken: test.CancellationToken);
            Assert.IsTrue(result.IsError, $"{tool} mal skončiť chybou: {Text(result)}");
            Called.Add(tool);
            return Text(result);
        }

        private static string Text(CallToolResult result) => string.Join(" ", result.Content.OfType<TextContentBlock>().Select(t => t.Text));

        public ValueTask DisposeAsync() => client.DisposeAsync();
    }

    /// <summary>
    ///     Server s povolenými zmenami nad hostiteľom.
    /// </summary>
    private async Task<(GtnMcpServer Server, Session Session)> Start(TestSimulatorHost host)
    {
        var server = new GtnMcpServer();
        var settings = GtnMcpServerTests.Enabled(allowWrites: true);
        await server.ApplyAsync(new SimulatorAccess(host, null), settings);
        Assert.IsNull(server.Error, server.Error);
        var client = await GtnMcpServerTests.Connect(server, settings, TestContext.CancellationToken);
        var tools = await client.ListToolsAsync(cancellationToken: TestContext.CancellationToken);
        return (server, new Session(client, tools.ToDictionary(t => t.Name, t => t.ProtocolTool.OutputSchema), TestContext));
    }

    private static TestSimulatorHost Iniss339Host() => new(new GvdStations(SimulationFixture.Gvd), SimulationFixture.TestDataDir)
    {
        DelayReasons = [new DelayReason(1, "PORUCHA", "porucha na trati", true), new DelayReason(2, "POCASIE", "nepriaznive pocasie", true)]
    };

    private static TrainRun RunOf(TestSimulatorHost host, string number) => host.Engine!.Runs!.Single(run => run.Train.Number == number);

    [TestMethod]
    public async Task KazdyNastroj_VysledokPodlaSchemy()
    {
        using var host = Iniss339Host();
        var (server, mcp) = await Start(host);
        using var serverScope = server;
        await using var session = mcp;

        // stav, stanica a grafikon bez planu
        var status = await mcp.Call("get_status");
        Assert.AreEqual("iniss339", status.GetProperty("gvd").GetProperty("system").GetString());
        Assert.AreEqual(5461360, status.GetProperty("gvd").GetProperty("stations")[0].GetProperty("station").GetInt32());
        Assert.AreEqual(JsonValueKind.Null, status.GetProperty("plan").ValueKind);
        var station = await mcp.Call("get_station");
        CollectionAssert.AreEqual(new[] { "1A", "2", "3" }, station.GetProperty("tracks").EnumerateArray().Select(t => t.GetProperty("key").GetString()).ToArray());
        Assert.AreEqual(2, station.GetProperty("delayReasons").GetArrayLength());
        Assert.AreEqual(1, (await mcp.Call("list_trains", new() { ["text"] = "2005" })).GetProperty("total").GetInt32());
        Assert.AreEqual(0, (await mcp.Call("list_trains", new() { ["text"] = "2009", ["day"] = "2024-01-03" })).GetProperty("total").GetInt32(),
            "2009 nejde v ziadny den");
        StringAssert.Contains(await mcp.Error("list_runs"), "plan.none");
        StringAssert.Contains(await mcp.Error("get_station", new() { ["station"] = "Vrch" }), "station.notFound");

        // plan dna: model nahody, jazdy, udalosti so spravami
        var planned = await mcp.Call("plan_day", new() { ["day"] = Day, ["from"] = "06:00:00", ["seed"] = 5 });
        Assert.AreEqual(Day, planned.GetProperty("plan").GetProperty("day").GetString());
        Assert.AreEqual(5, planned.GetProperty("plan").GetProperty("seed").GetInt32());
        Assert.IsFalse(planned.GetProperty("plan").GetProperty("running").GetBoolean());
        Assert.IsGreaterThan(0, (await mcp.Call("list_runs")).GetProperty("total").GetInt32());
        Assert.AreEqual(1, (await mcp.Call("list_runs", new() { ["text"] = "2005", ["state"] = "pending" })).GetProperty("total").GetInt32());
        StringAssert.Contains(await mcp.Error("list_runs", new() { ["state"] = "late" }), "runs.state");
        var run = await mcp.Call("get_run", new() { ["train"] = "2005" });
        Assert.AreEqual("2024-01-01T10:15:00", run.GetProperty("run").GetProperty("plannedArrival").GetString());
        var events = run.GetProperty("events").EnumerateArray().ToList();
        CollectionAssert.Contains(events.Select(e => e.GetProperty("event").GetString()).ToList(), "arrival");
        Assert.IsTrue(events.All(e => e.GetProperty("message").GetString()!.StartsWith("080", StringComparison.Ordinal)));
        StringAssert.Contains(await mcp.Error("get_run", new() { ["train"] = "9999" }), "run.notFound");

        // spojenie, rychlost a skok v case
        Assert.IsTrue((await mcp.Call("connect")).GetProperty("connection").GetProperty("connected").GetBoolean());
        Assert.AreEqual(10, (await mcp.Call("set_speed", new() { ["speed"] = 7 })).GetProperty("plan").GetProperty("speed").GetInt32());
        StringAssert.Contains(await mcp.Error("set_speed", new() { ["speed"] = 0 }), "speed.range");
        var jumped = await mcp.Call("jump_to", new() { ["time"] = "2024-01-01T10:00:00" });
        Assert.AreEqual("2024-01-01T10:00:00", jumped.GetProperty("plan").GetProperty("virtualTime").GetString());

        // udalost hned: odide INISSu a je v denniku; odpoved INISSu sa k nej priradi
        var now = await mcp.Call("send_event_now", new() { ["train"] = "2005", ["event"] = "arrival" });
        Assert.AreEqual(-15.0, now.GetProperty("run").GetProperty("arrivalDelay").GetDouble(), "prichod o 10:00 namiesto 10:15");
        var sent = await mcp.Call("get_messages", new() { ["train"] = "2005", ["kinds"] = new[] { "sent" } });
        Assert.IsGreaterThan(0, sent.GetProperty("messages").GetArrayLength());
        var arrival = sent.GetProperty("messages").EnumerateArray().Single(message => message.GetProperty("event").GetString() == "arrival");
        host.Respond(RunOf(host, "2005"), new GtnLogEntry(new DateTime(2024, 1, 1, 10, 0, 1), arrival.GetProperty("message").GetString()!, "OK, meskanie -15"));
        var answer = await mcp.Call("wait_for_messages",
            new() { ["after"] = arrival.GetProperty("sequence").GetInt64(), ["kinds"] = new[] { "response" }, ["timeoutSeconds"] = 5 });
        Assert.IsFalse(answer.GetProperty("timedOut").GetBoolean());
        var response = answer.GetProperty("messages")[0];
        Assert.AreEqual("response", response.GetProperty("kind").GetString());
        Assert.AreEqual(arrival.GetProperty("sequence").GetInt64(), response.GetProperty("replyTo").GetInt64());
        Assert.IsTrue(response.GetProperty("ok").GetBoolean());
        Assert.IsTrue((await mcp.Call("list_runs", new() { ["text"] = "2005" })).GetProperty("runs")[0].GetProperty("responseOk").GetBoolean());
        var waited = await mcp.Call("wait_for_messages", new() { ["after"] = answer.GetProperty("last").GetInt64(), ["timeoutSeconds"] = 1 });
        Assert.IsTrue(waited.GetProperty("timedOut").GetBoolean());

        // rucne spravy
        var manual = await mcp.Call("send_message", new() { ["type"] = "0804", ["train"] = "2007", ["routeKind"] = "exit" });
        StringAssert.StartsWith(manual.GetProperty("message").GetString(), "0804");
        Assert.AreEqual(JsonValueKind.Null, manual.GetProperty("warning").ValueKind);
        Assert.AreEqual(host.Sent[^1], manual.GetProperty("message").GetString());
        await mcp.Call("send_message", new() { ["type"] = "0806", ["train"] = "2007", ["express"] = true });
        var raw = await mcp.Call("send_message", new() { ["type"] = "0802", ["train"] = "1", ["text"] = "nezmysel" });
        Assert.IsNotNull(raw.GetProperty("warning").GetString());
        StringAssert.Contains(await mcp.Error("send_message", new() { ["type"] = "0809", ["train"] = "2007" }), "message.type");

        // upravy planu
        var delayed = await mcp.Call("set_run_delay", new() { ["train"] = "2007", ["departure"] = 5 });
        Assert.AreEqual(5.0, delayed.GetProperty("run").GetProperty("departureDelay").GetDouble());
        Assert.IsTrue(delayed.GetProperty("run").GetProperty("changed").GetBoolean());
        StringAssert.Contains(await mcp.Error("set_run_delay", new() { ["train"] = "2007" }), "delay.none");
        Assert.AreEqual(1, (await mcp.Call("add_delay", new() { ["minutes"] = 3, ["trains"] = new[] { "2007" } })).GetProperty("changed").GetInt32());
        Assert.AreEqual(8.0, RunOf(host, "2007").DepartureDelay.TotalMinutes);
        Assert.IsGreaterThan(0, (await mcp.Call("add_delay", new() { ["minutes"] = 2, ["from"] = "2024-01-01T20:00:00" })).GetProperty("changed").GetInt32());
        Assert.AreEqual("3", (await mcp.Call("set_run_track", new() { ["train"] = "2007", ["track"] = "3" })).GetProperty("run").GetProperty("track").GetString());
        StringAssert.Contains(await mcp.Error("set_run_track", new() { ["train"] = "2007", ["track"] = "9" }), "track.notFound");
        Assert.AreEqual(1, (await mcp.Call("set_delay_reason", new() { ["train"] = "2007", ["reason"] = 1 })).GetProperty("run").GetProperty("delayReason").GetInt32());
        Assert.IsTrue((await mcp.Call("suppress_run", new() { ["train"] = "2007" })).GetProperty("run").GetProperty("suppressed").GetBoolean());
        Assert.IsFalse((await mcp.Call("revert_run", new() { ["train"] = "2007" })).GetProperty("run").GetProperty("suppressed").GetBoolean());
        StringAssert.Contains(await mcp.Error("send_event_now", new() { ["train"] = "2005", ["event"] = "arrival" }), "edit.");
        var closure = await mcp.Call("close_track", new() { ["track"] = "1A", ["from"] = "2024-01-01T06:00:00", ["to"] = "2024-01-02T06:00:00" });
        Assert.AreEqual("1A", closure.GetProperty("track").GetString());
        Assert.IsTrue(closure.GetProperty("moved").EnumerateArray().All(move => move.GetProperty("track").GetString() != "1A"));
        StringAssert.Contains(await mcp.Error("close_track", new() { ["track"] = "2", ["from"] = "2024-01-01T08:00:00", ["to"] = "2024-01-01T07:00:00" }),
            "closure.range");
        Assert.IsGreaterThan(0, (await mcp.Call("list_runs", new() { ["state"] = "changed" })).GetProperty("total").GetInt32());

        // beh: start, pauza, zastavenie vrati den na zaciatok planu
        Assert.IsTrue((await mcp.Call("start_simulation")).GetProperty("plan").GetProperty("running").GetBoolean());
        Assert.IsFalse((await mcp.Call("pause_simulation")).GetProperty("plan").GetProperty("running").GetBoolean());
        var stopped = await mcp.Call("stop_simulation");
        Assert.AreEqual("2024-01-01T06:00:00", stopped.GetProperty("plan").GetProperty("virtualTime").GetString());

        // scenar s rucnymi zmenami; plan so zmenami sa zahodi len vyslovne
        var scenario = Path.Combine(Path.GetTempPath(), $"mcp-{Guid.NewGuid():N}.gtn");
        var changedRuns = host.Engine!.Runs!.Count(item => item.IsChanged);
        ScenarioFile.Write(scenario, DayScenario.Capture(host.Stations!, host.Engine.Day, host.Engine.PlannedFrom, host.Engine.Options, host.Engine.Runs!));
        StringAssert.Contains(await mcp.Error("plan_day", new() { ["day"] = Day }), "plan.changed");
        var replayed = await mcp.Call("plan_day", new() { ["scenario"] = scenario, ["discardChanges"] = true });
        File.Delete(scenario);
        Assert.AreEqual(0, replayed.GetProperty("scenarioFailures").GetArrayLength(), replayed.ToString());
        Assert.AreEqual(changedRuns, replayed.GetProperty("plan").GetProperty("changedRuns").GetInt32(), "scenar zopakuje zmeny");
        StringAssert.Contains(await mcp.Error("plan_day", new() { ["scenario"] = "C:\\neexistuje\\den.gtn", ["discardChanges"] = true }), "scenario.notFound");

        // realny cas: dnesok od teraz rychlostou 1
        var real = await mcp.Call("run_now", new() { ["discardChanges"] = true });
        Assert.AreEqual(1, real.GetProperty("plan").GetProperty("speed").GetInt32());
        Assert.IsTrue(real.GetProperty("plan").GetProperty("running").GetBoolean());
        await mcp.Call("pause_simulation");

        // usek dna: beh sa sam pozastavi na konci, agent na to pocka
        StringAssert.Contains(await mcp.Error("plan_day", new() { ["day"] = Day, ["from"] = "10:00:00", ["until"] = "09:00:00" }), "plan.until");
        Assert.AreEqual(DateTime.Today, host.Engine!.Day, "chybny koniec nezahodil plan dnesoka");
        var section = await mcp.Call("plan_day", new() { ["day"] = Day, ["from"] = "10:00:00", ["until"] = "10:20:00", ["seed"] = 5 });
        Assert.AreEqual("2024-01-01T10:20:00", section.GetProperty("plan").GetProperty("until").GetString());
        await mcp.Call("set_speed", new() { ["speed"] = 600 });
        await mcp.Call("start_simulation");
        var end = await mcp.Call("wait_for_time", new() { ["timeoutSeconds"] = 30 });
        Assert.AreEqual("paused", end.GetProperty("outcome").GetString());
        Assert.AreEqual("2024-01-01T10:20:00", end.GetProperty("status").GetProperty("plan").GetProperty("virtualTime").GetString());
        Assert.AreEqual("reached", (await mcp.Call("wait_for_time", new() { ["time"] = "2024-01-01T10:10:00" })).GetProperty("outcome").GetString());
        await mcp.Call("start_simulation");
        Assert.AreEqual("timedOut", (await mcp.Call("wait_for_time", new() { ["time"] = "2024-01-02T10:00:00", ["timeoutSeconds"] = 1 }))
            .GetProperty("outcome").GetString());
        StringAssert.Contains(await mcp.Error("wait_for_time", new() { ["timeoutSeconds"] = 0 }), "wait.timeout");
        await mcp.Call("pause_simulation");

        // grafikon znova, zaneprazdnene okno, odpojenie
        Assert.AreEqual(JsonValueKind.Null, (await mcp.Call("open_gvd")).GetProperty("plan").ValueKind);
        StringAssert.Contains(await mcp.Error("open_gvd", new() { ["path"] = "relativny" }), "gvd.notFound");
        host.Busy = true;
        StringAssert.Contains(await mcp.Error("connect"), "simulator.busy");
        host.Busy = false;
        Assert.IsFalse((await mcp.Call("disconnect")).GetProperty("connection").GetProperty("connected").GetBoolean());
        StringAssert.Contains(await mcp.Error("send_message", new() { ["type"] = "0802", ["train"] = "2005" }), "message.notSent");
        Assert.AreEqual("failed", (await mcp.Call("get_messages", new() { ["kinds"] = new[] { "failed" } })).GetProperty("messages")[0].GetProperty("kind").GetString());
        Assert.IsNotEmpty(host.Reports, "agent sa zapisuje do zaznamu okna");

        CollectionAssert.AreEquivalent(mcp.Tools.ToList(), mcp.Called.ToList(), "kazdy nastroj volany v teste");
    }

    [TestMethod]
    public async Task ViacStanic_MeskaniePrenesieDoDalsichStanic()
    {
        var fixture = new MultiStationFixture();
        try
        {
            using var host = new TestSimulatorHost();
            var (server, mcp) = await Start(host);
            using var serverScope = server;
            await using var session = mcp;

            var opened = await mcp.Call("open_gvd", new() { ["path"] = Path.Combine(fixture.DataDir, "2030"), ["stations"] = new[] { "all" } });
            Assert.AreEqual("iniss2", opened.GetProperty("gvd").GetProperty("system").GetString());
            Assert.AreEqual(3, opened.GetProperty("gvd").GetProperty("stations").GetArrayLength());
            await mcp.Call("plan_day", new() { ["day"] = "2030-01-07" });

            StringAssert.Contains(await mcp.Error("get_run", new() { ["train"] = "1001" }), "run.ambiguous");
            var middle = await mcp.Call("get_run", new() { ["train"] = "1001", ["station"] = MultiStationFixture.B.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            Assert.AreEqual(MultiStationFixture.A, middle.GetProperty("previous").GetProperty("station").GetInt32());
            Assert.AreEqual(MultiStationFixture.C, middle.GetProperty("next").GetProperty("station").GetInt32());

            var changed = await mcp.Call("set_run_delay", new() { ["train"] = "1001", ["station"] = "01 Lipovec", ["departure"] = 10 });
            var following = changed.GetProperty("following").EnumerateArray().ToList();
            Assert.HasCount(2, following);
            Assert.IsTrue(following.All(item => item.GetProperty("arrivalDelay").GetDouble() >= 10), "meskanie ide do dalsich stanic");

            StringAssert.Contains(await mcp.Error("get_station"), "station.required");
            StringAssert.Contains(await mcp.Error("send_message", new() { ["type"] = "0805", ["train"] = "1001", ["station"] = "01 Lipovec" }), "message.iniss2");
            StringAssert.Contains(await mcp.Error("set_delay_reason", new() { ["train"] = "1001", ["station"] = "01 Lipovec", ["reason"] = 1 }), "reason.iniss2");

            // INISS2 paruje podla pravidelneho casu - nastroj ho doplni z planu
            await mcp.Call("connect");
            var message = await mcp.Call("send_message", new() { ["type"] = "0802", ["train"] = "1001", ["station"] = "02 Horany" });
            Assert.AreEqual(JsonValueKind.Null, message.GetProperty("warning").ValueKind, message.ToString());
            Assert.IsTrue(GtnEncoder.TryDecode(message.GetProperty("message").GetString()!, out var decoded, out _));
            // sprava nema rok - na den a cas staci mesiac
            Assert.AreEqual("07.01. 08:20", decoded?.RegularTime?.ToString("dd.MM. HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        }
        finally
        {
            fixture.Delete();
        }
    }

    [TestMethod]
    public async Task Zmena_ZaneprazdneneOknoOdmietne()
    {
        using var host = Iniss339Host();
        host.Busy = true;
        var access = new SimulatorAccess(host, null);

        var error = await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => RunTools.PlanDay(access, new DateOnly(2024, 1, 1)));

        StringAssert.Contains(error.Message, "simulator.busy");
        Assert.IsNull(host.Engine, "nic sa nenaplanovalo");
    }
}
