using ToolsCore.Iniss.Tools;

namespace GTNSimulator.Data;

/// <summary>
///     Výber staníc INISS2 bez dialógu - z príkazového riadka (<c>--station</c>) alebo zo scenára. Stanica sa zadáva
///     identifikátorom alebo názvom priečinka zo zoznamu grafikonov (veľkosť písmen a diakritika nerozhodujú),
///     <c>all</c> sú všetky stanice okrem zastávok.
/// </summary>
public sealed class StationSelector
{
    /// <summary>
    ///     Slovo pre všetky stanice okrem zastávok.
    /// </summary>
    public const string All = "all";

    private StationSelector(IReadOnlyList<string> tokens) => Tokens = tokens;

    /// <summary>
    ///     Zadané stanice tak, ako boli zadané, bez opakovaní.
    /// </summary>
    public IReadOnlyList<string> Tokens { get; }

    /// <summary>
    ///     Vytvorí výber zo zadaných staníc.
    /// </summary>
    /// <param name="tokens">Identifikátory, názvy alebo <see cref="All" />.</param>
    /// <returns>Výber.</returns>
    public static StationSelector Of(IEnumerable<string> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        return new StationSelector(tokens
            .Select(token => token.Trim())
            .Where(token => token.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList());
    }

    /// <summary>
    ///     Vytvorí výber z identifikátorov staníc.
    /// </summary>
    /// <param name="stationIds">Identifikátory staníc.</param>
    /// <returns>Výber.</returns>
    public static StationSelector Of(IEnumerable<int> stationIds)
    {
        ArgumentNullException.ThrowIfNull(stationIds);

        return Of(stationIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    ///     Vyberie stanice jedného grafikonu.
    /// </summary>
    /// <param name="stations">Stanice grafikonu v poradí zo zoznamu grafikonov.</param>
    /// <param name="missing">Sem sa pridajú zadané stanice, ktoré v grafikone nie sú.</param>
    /// <returns>Vybrané stanice v poradí zo zoznamu grafikonov.</returns>
    public IReadOnlyList<Iniss2Station> Select(IReadOnlyList<Iniss2Station> stations, ICollection<string> missing)
    {
        ArgumentNullException.ThrowIfNull(stations);
        ArgumentNullException.ThrowIfNull(missing);

        var all = Tokens.Any(IsAll);
        var named = Tokens.Where(token => !IsAll(token)).ToList();

        foreach (var token in named.Where(token => !stations.Any(station => Matches(station, token))))
            missing.Add(token);

        return stations
            .Where(station => all && !station.IsStop || named.Exists(token => Matches(station, token)))
            .ToList();
    }

    /// <inheritdoc />
    public override string ToString() => string.Join(",", Tokens);

    private static bool IsAll(string token) => string.Equals(token, All, StringComparison.OrdinalIgnoreCase);

    private static bool Matches(Iniss2Station station, string token) =>
        int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? station.Number == number
            : string.Equals(StringUtils.RemoveDiacritics(station.Name), StringUtils.RemoveDiacritics(token), StringComparison.OrdinalIgnoreCase);
}
