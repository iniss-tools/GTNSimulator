using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Authentication;
using System.Text.Json;
using GTNSimulator.Properties;
using GTNSimulator.Tools;
using GTNSimulator.XML;
using StationSimulator.Contracts.Auth;
using StationSimulator.Contracts.Recordings;

namespace GTNSimulator.Net;

/// <summary>
///     Volania API StationSimulatora s jeho kontraktmi. S kľúčom ide ako <c>Authorization: Bearer</c>, každá požiadavka
///     má hlavičku <c>X-Requested-With</c> (bez nej simulátor zmenu odmietne) a presmerovanie sa nenasleduje - prišlo by
///     o kľúč; presmerovanie na HTTPS sa ohlási.
/// </summary>
public sealed class StationSimulatorClient : IStationSimulatorApi, IDisposable
{
    /// <summary>
    ///     Oprávnenie na spustenie a zastavenie záznamu.
    /// </summary>
    public const string RecordingsPermission = "recordings.manage";

    /// <summary>
    ///     Oprávnenie na zoznam a porovnanie záznamov.
    /// </summary>
    public const string ViewPermission = "simulator.view";

    private static readonly TimeSpan ShortTimeout = TimeSpan.FromSeconds(15);

    // porovnanie prehra oba zaznamy - pri dlhych zaznamoch trva
    private static readonly TimeSpan CompareTimeout = TimeSpan.FromMinutes(5);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly string _key;

    /// <summary>
    ///     Vytvorí klienta.
    /// </summary>
    /// <param name="baseUri">Webová adresa simulátora.</param>
    /// <param name="key">Prístupový kľúč; prázdny = bez kľúča.</param>
    public StationSimulatorClient(Uri baseUri, string? key)
        : this(baseUri, key, new SocketsHttpHandler { AllowAutoRedirect = false })
    {
    }

    /// <summary>
    ///     Vytvorí klienta s vlastným spracovaním požiadaviek (testy).
    /// </summary>
    /// <param name="baseUri">Webová adresa simulátora.</param>
    /// <param name="key">Prístupový kľúč; prázdny = bez kľúča.</param>
    /// <param name="handler">Spracovanie požiadaviek.</param>
    public StationSimulatorClient(Uri baseUri, string? key, HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentNullException.ThrowIfNull(handler);

        BaseUri = baseUri.AbsoluteUri.EndsWith('/') ? baseUri : new Uri(baseUri.AbsoluteUri + "/");
        _key = key?.Trim() ?? "";
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.Add("X-Requested-With", "GTNSimulator");
    }

    /// <inheritdoc />
    public Uri BaseUri { get; }

    /// <summary>
    ///     Webová adresa simulátora z textu (<c>http://host:port</c>).
    /// </summary>
    /// <param name="text">Text adresy.</param>
    /// <returns>Adresa, alebo <see langword="null" />, ak nie je platná adresa HTTP alebo HTTPS.</returns>
    public static Uri? ParseUrl(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) ? uri : null;

    /// <summary>
    ///     Odkaz na porovnanie dvoch záznamov vo webe simulátora.
    /// </summary>
    /// <param name="baseUri">Webová adresa simulátora (aj s cestou, ak beží za proxy).</param>
    /// <param name="a">Prvý záznam.</param>
    /// <param name="b">Druhý záznam.</param>
    /// <returns>Adresa stránky porovnania.</returns>
    public static string CompareUrl(Uri baseUri, string a, string b)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        var root = baseUri.GetLeftPart(UriPartial.Path);
        if (!root.EndsWith('/'))
            root += "/";

        return $"{root}#/recordings/compare?a={Uri.EscapeDataString(a)}&b={Uri.EscapeDataString(b)}";
    }

    /// <inheritdoc />
    public async Task<MeDto?> GetMeAsync(CancellationToken cancel)
    {
        using var response = await SendAsync(HttpMethod.Get, "api/auth/me", null, ShortTimeout, cancel).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        await ThrowIfFailedAsync(response, cancel).ConfigureAwait(false);
        return await ReadAsync<MeDto>(response, cancel).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<RecordingsDto> GetRecordingsAsync(CancellationToken cancel) =>
        CallAsync<RecordingsDto>(HttpMethod.Get, "api/recordings", null, ShortTimeout, cancel);

    /// <inheritdoc />
    public Task<RecorderStatusDto> StartRecordingAsync(string note, CancellationToken cancel) =>
        CallAsync<RecorderStatusDto>(HttpMethod.Post, "api/recordings/start", JsonContent.Create(new StartRecordingRequest(note), options: Json),
            ShortTimeout, cancel);

    /// <inheritdoc />
    public Task<RecorderStatusDto> StopRecordingAsync(CancellationToken cancel) =>
        CallAsync<RecorderStatusDto>(HttpMethod.Post, "api/recordings/stop", null, ShortTimeout, cancel);

    /// <inheritdoc />
    public Task<RecordingComparisonDto> CompareAsync(string a, string b, CancellationToken cancel) =>
        CallAsync<RecordingComparisonDto>(HttpMethod.Get, $"api/recordings/compare?a={Uri.EscapeDataString(a)}&b={Uri.EscapeDataString(b)}", null,
            CompareTimeout, cancel);

    /// <inheritdoc />
    public void Dispose() => _http.Dispose();

    private async Task<T> CallAsync<T>(HttpMethod method, string path, HttpContent? content, TimeSpan timeout, CancellationToken cancel)
    {
        using var response = await SendAsync(method, path, content, timeout, cancel).ConfigureAwait(false);
        await ThrowIfFailedAsync(response, cancel).ConfigureAwait(false);
        return await ReadAsync<T>(response, cancel).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content, TimeSpan timeout, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(method, new Uri(BaseUri, path)) { Content = content };
        if (_key.Length > 0)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _key);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, limit.Token).ConfigureAwait(false);
        }
        catch (HttpRequestException e) when (e.InnerException is AuthenticationException || e.HttpRequestError == HttpRequestError.SecureConnectionError)
        {
            throw new StationSimulatorException(Texts.F(Resources.Sim_Untrusted, BaseUri), e);
        }
        catch (HttpRequestException e)
        {
            throw new StationSimulatorException(Texts.F(Resources.Sim_Offline, BaseUri, e.Message), e);
        }
        catch (OperationCanceledException e) when (!cancel.IsCancellationRequested)
        {
            throw new StationSimulatorException(Texts.F(Resources.Sim_Timeout, BaseUri, (int)timeout.TotalSeconds), e);
        }

        if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { IsAbsoluteUri: true } location
                                                         && location.Scheme == Uri.UriSchemeHttps)
        {
            response.Dispose();
            throw new StationSimulatorException(Texts.F(Resources.Sim_HttpsRequired, location.GetLeftPart(UriPartial.Authority) + "/"));
        }

        return response;
    }

    private async Task ThrowIfFailedAsync(HttpResponseMessage response, CancellationToken cancel)
    {
        if (response.IsSuccessStatusCode)
            return;

        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new StationSimulatorException(Texts.F(_key.Length == 0 ? Resources.Sim_KeyMissing : Resources.Sim_KeyRejected, BaseUri,
                StationSimulatorSettings.KeyVariable));

        var detail = await ProblemAsync(response, cancel).ConfigureAwait(false);
        throw new StationSimulatorException(response.StatusCode == HttpStatusCode.Forbidden
            ? Texts.F(Resources.Sim_Forbidden, BaseUri, detail)
            : Texts.F(Resources.Sim_Rejected, (int)response.StatusCode, detail));
    }

    /// <summary>
    ///     Popis chyby z odpovede ProblemDetails - <c>detail</c>, inak <c>title</c>, s kódom chyby simulátora.
    /// </summary>
    private static async Task<string> ProblemAsync(HttpResponseMessage response, CancellationToken cancel)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            using var problem = JsonDocument.Parse(text);
            var root = problem.RootElement;
            var detail = Text(root, "detail") ?? Text(root, "title") ?? response.ReasonPhrase ?? "";
            return Text(root, "code") is { } code ? $"{detail} ({code})" : detail;
        }
        catch (JsonException)
        {
            return response.ReasonPhrase ?? "";
        }

        static string? Text(JsonElement root, string name) =>
            root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
    }

    private async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancel)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(Json, cancel).ConfigureAwait(false)
                   ?? throw new StationSimulatorException(Texts.F(Resources.Sim_BadResponse, BaseUri));
        }
        catch (JsonException e)
        {
            throw new StationSimulatorException(Texts.F(Resources.Sim_BadResponse, BaseUri), e);
        }
    }
}
