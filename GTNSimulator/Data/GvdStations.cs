using System.Collections;
using GTNSimulator.Properties;
using GTNSimulator.Tools;

namespace GTNSimulator.Data;

/// <summary>
///     Stanice grafikonu, ktoré simulátor simuluje naraz. Grafikon INISS 3.39 má vždy jednu stanicu, server INISS2
///     môže mať viac staníc jedného grafikonu.
/// </summary>
public sealed class GvdStations : IReadOnlyList<GvdData>
{
    private readonly List<GvdData> _stations;

    /// <summary>
    ///     Vytvorí zoznam staníc.
    /// </summary>
    /// <param name="stations">Stanice v poradí, v akom ich má simulátor ukazovať.</param>
    /// <exception cref="ArgumentException">Ak je zoznam prázdny, stanica je v ňom dvakrát alebo viac staníc nie je
    ///     zo servera INISS2.</exception>
    public GvdStations(IEnumerable<GvdData> stations)
    {
        ArgumentNullException.ThrowIfNull(stations);

        _stations = stations.ToList();

        if (_stations.Count == 0)
            throw new ArgumentException(Resources.Error_NoStations, nameof(stations));

        if (_stations.GroupBy(station => station.StationId).FirstOrDefault(group => group.Count() > 1) is { } twice)
            throw new ArgumentException(Texts.F(Resources.Error_StationTwice, twice.Key), nameof(stations));

        if (_stations.Count > 1 && _stations.Any(station => !station.IsIniss2))
            throw new ArgumentException(Resources.Error_StationsNotIniss2, nameof(stations));
    }

    /// <summary>
    ///     Vytvorí zoznam s jednou stanicou.
    /// </summary>
    /// <param name="station">Stanica.</param>
    public GvdStations(GvdData station) : this([station ?? throw new ArgumentNullException(nameof(station))])
    {
    }

    /// <inheritdoc />
    public GvdData this[int index] => _stations[index];

    /// <inheritdoc />
    public int Count => _stations.Count;

    /// <summary>
    ///     Prvá stanica.
    /// </summary>
    public GvdData First => _stations[0];

    /// <summary>
    ///     Simuluje sa viac staníc naraz.
    /// </summary>
    public bool IsMultiple => _stations.Count > 1;

    /// <summary>
    ///     Stanice patria serveru INISS2.
    /// </summary>
    public bool IsIniss2 => First.IsIniss2;

    /// <summary>
    ///     Údaje servera INISS2 spoločné pre všetky stanice (port a log GTN), alebo <see langword="null" /> pri INISS 3.39.
    /// </summary>
    public Iniss2Source? Iniss2 => First.Iniss2;

    /// <summary>
    ///     Nájde stanicu podľa identifikátora.
    /// </summary>
    /// <param name="stationId">Identifikátor stanice z grafikonu.</param>
    /// <returns>Stanica, alebo <see langword="null" />, ak medzi simulovanými nie je.</returns>
    public GvdData? Find(int stationId) => _stations.FirstOrDefault(station => station.StationId == stationId);

    /// <summary>
    ///     Poradie stanice v zozname.
    /// </summary>
    /// <param name="station">Stanica.</param>
    /// <returns>Poradie, alebo -1, ak v zozname nie je.</returns>
    public int IndexOf(GvdData station) => _stations.IndexOf(station);

    /// <inheritdoc />
    public IEnumerator<GvdData> GetEnumerator() => _stations.GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
