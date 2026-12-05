using System.Net;
using System.Text;
using GTNSimulator.Net;
using GTNSimulator.XML;

namespace GTNSimulatorTests;

/// <summary>
///     Klient API StationSimulatora nad falošným spracovaním požiadaviek: hlavičky a kľúč, cesty s adresou za proxy,
///     chyby prístupu, presmerovanie na HTTPS, nečitateľná odpoveď a odkaz na porovnanie vo webe.
/// </summary>
[TestClass]
public sealed class StationSimulatorClientTests
{
    private const string Recordings = """
        {"items":[{"name":"rec-1","size":10,"created":"2026-12-05T08:00:00+01:00","duration":60,"lines":[1],"frames":5,"note":"x"}],
         "recorder":{"recording":false,"name":null,"started":null,"entries":0,"bytes":0},"replay":null}
        """;

    public TestContext TestContext { get; set; } = null!;

    private static StationSimulatorClient Client(string url, string? key, Func<HttpRequestMessage, HttpResponseMessage> respond, out FakeHandler handler)
    {
        handler = new FakeHandler(respond);
        return new StationSimulatorClient(new Uri(url), key, handler);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [TestMethod]
    public async Task Poziadavka_MaKlucAHlavicku()
    {
        using var client = Client("http://sim:5470", "sk_123", _ => Json(HttpStatusCode.OK, Recordings), out var handler);

        var recordings = await client.GetRecordingsAsync(TestContext.CancellationToken);

        Assert.AreEqual("rec-1", recordings.Items.Single().Name);
        var request = handler.Requests.Single();
        Assert.AreEqual("http://sim:5470/api/recordings", request.Uri);
        Assert.AreEqual("Bearer sk_123", request.Authorization);
        Assert.AreEqual("GTNSimulator", request.RequestedWith);
    }

    [TestMethod]
    public async Task AdresaSCestou_CestaOstane()
    {
        using var client = Client("https://proxy/sim", null, _ => Json(HttpStatusCode.OK, Recordings), out var handler);

        await client.GetRecordingsAsync(TestContext.CancellationToken);

        Assert.AreEqual("https://proxy/sim/api/recordings", handler.Requests.Single().Uri);
        Assert.IsNull(handler.Requests.Single().Authorization);
    }

    [TestMethod]
    public async Task Start_PosliePoznamku()
    {
        using var client = Client("http://sim:5470", null,
            _ => Json(HttpStatusCode.OK, """{"recording":true,"name":"rec-2","started":null,"entries":0,"bytes":0}"""), out var handler);

        var status = await client.StartRecordingAsync("gtnsim:{}", TestContext.CancellationToken);

        Assert.AreEqual("rec-2", status.Name);
        Assert.AreEqual(HttpMethod.Post, handler.Requests.Single().Method);
        Assert.AreEqual("""{"note":"gtnsim:{}"}""", handler.Requests.Single().Body);
    }

    [TestMethod]
    public async Task Me_SimulatorBezPrihlasovania_VratiNull()
    {
        using var client = Client("http://sim:5470", null, _ => new HttpResponseMessage(HttpStatusCode.NotFound), out _);

        Assert.IsNull(await client.GetMeAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("sk_zly")]
    public async Task Neprihlaseny_HlasiKlucAPremennu(string? key)
    {
        using var client = Client("http://sim:5470", key, _ => new HttpResponseMessage(HttpStatusCode.Unauthorized), out _);

        var error = await Assert.ThrowsExactlyAsync<StationSimulatorException>(() => client.GetRecordingsAsync(TestContext.CancellationToken));

        StringAssert.Contains(error.Message, StationSimulatorSettings.KeyVariable);
    }

    [TestMethod]
    public async Task Zakazane_HlasiDetailAKod()
    {
        using var client = Client("http://sim:5470", "sk_123",
            _ => Json(HttpStatusCode.Forbidden, """{"title":"Forbidden","detail":"Chýba oprávnenie","code":"auth.forbidden"}"""), out _);

        var error = await Assert.ThrowsExactlyAsync<StationSimulatorException>(() => client.StopRecordingAsync(TestContext.CancellationToken));

        StringAssert.Contains(error.Message, "Chýba oprávnenie (auth.forbidden)");
    }

    [TestMethod]
    public async Task PresmerovanieNaHttps_HlasiAdresu()
    {
        using var client = Client("http://sim:5470", "sk_123", _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TemporaryRedirect);
            response.Headers.Location = new Uri("https://sim:5471/api/recordings");
            return response;
        }, out _);

        var error = await Assert.ThrowsExactlyAsync<StationSimulatorException>(() => client.GetRecordingsAsync(TestContext.CancellationToken));

        StringAssert.Contains(error.Message, "https://sim:5471/");
    }

    [TestMethod]
    public async Task NecitatelnaOdpoved_JeChyba()
    {
        using var client = Client("http://sim:5470", null, _ => Json(HttpStatusCode.OK, "<html>"), out _);

        await Assert.ThrowsExactlyAsync<StationSimulatorException>(() => client.GetRecordingsAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task Nedostupny_JeChyba()
    {
        using var client = Client("http://sim:5470", null, _ => throw new HttpRequestException("odmietnute"), out _);

        var error = await Assert.ThrowsExactlyAsync<StationSimulatorException>(() => client.GetRecordingsAsync(TestContext.CancellationToken));

        StringAssert.Contains(error.Message, "odmietnute");
    }

    [TestMethod]
    [DataRow("http://sim:5470", "http://sim:5470/#/recordings/compare?a=rec%201&b=a%26b")]
    [DataRow("https://proxy/sim", "https://proxy/sim/#/recordings/compare?a=rec%201&b=a%26b")]
    public void CompareUrl_EscapujeNazvy(string url, string expected) =>
        Assert.AreEqual(expected, StationSimulatorClient.CompareUrl(new Uri(url), "rec 1", "a&b"));

    [TestMethod]
    [DataRow("http://localhost:5470", true)]
    [DataRow(" https://sim:5471/ ", true)]
    [DataRow("ftp://sim", false)]
    [DataRow("sim:5470", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void ParseUrl_LenHttp(string? text, bool valid) => Assert.AreEqual(valid, StationSimulatorClient.ParseUrl(text) is not null);

    /// <summary>
    ///     Odpovedá podľa funkcie a zapamätá si požiadavky - klient ich po odoslaní zahodí, preto len ich údaje.
    /// </summary>
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<SentRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new SentRequest(request.Method, request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("X-Requested-With", out var values) ? values.Single() : null, body));
            return respond(request);
        }
    }

    private sealed record SentRequest(HttpMethod Method, string Uri, string? Authorization, string? RequestedWith, string? Body);
}
