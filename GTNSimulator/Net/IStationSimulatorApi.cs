using StationSimulator.Contracts.Auth;
using StationSimulator.Contracts.Recordings;

namespace GTNSimulator.Net;

/// <summary>
///     Časť API StationSimulatora, ktorú potrebuje regresný beh - prístup, záznam komunikácie tabúľ a porovnanie dvoch
///     záznamov. Chyby hlási výnimkou <see cref="StationSimulatorException" />.
/// </summary>
public interface IStationSimulatorApi
{
    /// <summary>
    ///     Webová adresa simulátora.
    /// </summary>
    Uri BaseUri { get; }

    /// <summary>
    ///     Prihlásenie a oprávnenia kľúča (<c>GET /api/auth/me</c>).
    /// </summary>
    /// <param name="cancel">Zrušenie.</param>
    /// <returns>Prihlásenie, alebo <see langword="null" />, ak ho simulátor nepozná (starší bez prihlasovania).</returns>
    Task<MeDto?> GetMeAsync(CancellationToken cancel);

    /// <summary>
    ///     Záznamy so stavom záznamu a prehrávania (<c>GET /api/recordings</c>).
    /// </summary>
    /// <param name="cancel">Zrušenie.</param>
    /// <returns>Záznamy.</returns>
    Task<RecordingsDto> GetRecordingsAsync(CancellationToken cancel);

    /// <summary>
    ///     Začne záznam komunikácie všetkých liniek (<c>POST /api/recordings/start</c>).
    /// </summary>
    /// <param name="note">Poznámka záznamu.</param>
    /// <param name="cancel">Zrušenie.</param>
    /// <returns>Stav záznamu s jeho názvom.</returns>
    Task<RecorderStatusDto> StartRecordingAsync(string note, CancellationToken cancel);

    /// <summary>
    ///     Ukončí záznam (<c>POST /api/recordings/stop</c>).
    /// </summary>
    /// <param name="cancel">Zrušenie.</param>
    /// <returns>Stav záznamu.</returns>
    Task<RecorderStatusDto> StopRecordingAsync(CancellationToken cancel);

    /// <summary>
    ///     Porovná, čo ukazovali tabule v dvoch záznamoch (<c>GET /api/recordings/compare</c>).
    /// </summary>
    /// <param name="a">Prvý záznam (základ).</param>
    /// <param name="b">Druhý záznam.</param>
    /// <param name="cancel">Zrušenie.</param>
    /// <returns>Porovnanie po tabuliach.</returns>
    Task<RecordingComparisonDto> CompareAsync(string a, string b, CancellationToken cancel);
}
