using GTNSimulator.Properties;
using GTNSimulator.Tools;

namespace GTNSimulator.Data;

/// <summary>
///     Výber staníc otváraného priečinka bez okna - spoločný pre hlavné okno a beh z príkazového riadka bez okna. Priečinok
///     inštalácie, servera, dát alebo grafikonu INISS2 rozloží na stanice, iný priečinok (INISS 3.39, stanica INISS2) nechá
///     tak.
/// </summary>
public static class StationResolver
{
    /// <summary>
    ///     Priečinok grafikonu INISS2 - pri priečinku stanice jeho nadradený, inak priečinok bez zmeny.
    /// </summary>
    /// <param name="dir">Priečinok.</param>
    /// <returns>Priečinok grafikonu.</returns>
    public static string GrafikonDir(string dir) =>
        Iniss2GvdReader.IsStationDir(dir) ? Path.GetDirectoryName(Path.GetFullPath(dir))! : dir;

    /// <summary>
    ///     Priečinok grafikonu, do ktorého stanica patrí.
    /// </summary>
    /// <param name="station">Stanica INISS2.</param>
    /// <returns>Priečinok grafikonu.</returns>
    public static string GrafikonOf(Iniss2Station station)
    {
        ArgumentNullException.ThrowIfNull(station);

        return Path.GetDirectoryName(Path.GetFullPath(station.Directory))!;
    }

    /// <summary>
    ///     Stanice patria jednému grafikonu.
    /// </summary>
    /// <param name="stations">Stanice INISS2.</param>
    /// <returns><see langword="true" />, ak majú všetky rovnaký priečinok grafikonu.</returns>
    public static bool IsOneGrafikon(IReadOnlyList<Iniss2Station> stations) =>
        stations.Select(GrafikonOf).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1;

    /// <summary>
    ///     Priečinky vybraných staníc na načítanie a priečinok, ktorý si program zapamätá - pri jednej stanici jej priečinok,
    ///     pri viacerých priečinok grafikonu.
    /// </summary>
    /// <param name="selected">Vybrané stanice, aspoň jedna.</param>
    /// <returns>Priečinky staníc a zapamätaný priečinok.</returns>
    public static (IReadOnlyList<string> Dirs, string Project) Selection(IReadOnlyList<Iniss2Station> selected)
    {
        ArgumentNullException.ThrowIfNull(selected);

        return (selected.Select(station => station.Directory).ToList(), selected.Count == 1 ? selected[0].Directory : GrafikonOf(selected[0]));
    }

    /// <summary>
    ///     Stanice podľa výberu z príkazového riadka alebo scenára. Výber z viacerých grafikonov naraz nie je možný.
    /// </summary>
    /// <param name="stations">Stanice nájdené v otváranom priečinku.</param>
    /// <param name="selector">Výber staníc.</param>
    /// <param name="dir">Otváraný priečinok - do hlásenia.</param>
    /// <param name="problems">Sem pridá nenájdené stanice a iné problémy výberu.</param>
    /// <returns>Vybrané stanice, prázdny zoznam, ak sa nevybrala žiadna.</returns>
    public static IReadOnlyList<Iniss2Station> Select(IReadOnlyList<Iniss2Station> stations, StationSelector selector, string dir,
        ICollection<string> problems)
    {
        ArgumentNullException.ThrowIfNull(stations);
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(problems);

        var grafikons = stations.GroupBy(station => station.Group, StringComparer.OrdinalIgnoreCase).ToList();
        if (grafikons.Count > 1)
        {
            problems.Add(Texts.F(Resources.Args_StationGrafikons, dir));
            return [];
        }

        var missing = new List<string>();
        var picked = selector.Select(stations, missing);
        foreach (var token in missing)
            problems.Add(Texts.F(Resources.Args_StationMissing, token, grafikons[0].Key));

        return picked;
    }

    /// <summary>
    ///     Stanice otváraného priečinka bez dialógu - pre beh bez okna. Grafikon s viacerými stanicami bez výberu použije
    ///     stanice naposledy vybrané v okne programu.
    /// </summary>
    /// <param name="dir">Priečinok grafikonu INISS 3.39, stanice, grafikonu, dát alebo inštalácie INISS2.</param>
    /// <param name="selector">Výber staníc, alebo <see langword="null" />.</param>
    /// <param name="remembered">Naposledy vybrané stanice grafikonu.</param>
    /// <param name="problems">Sem pridá, prečo sa stanice určiť nedali.</param>
    /// <returns>Priečinky staníc a zapamätaný priečinok, alebo <see langword="null" />, ak sa stanice určiť nedali.</returns>
    public static (IReadOnlyList<string> Dirs, string Project)? Resolve(string dir, StationSelector? selector,
        Func<IReadOnlyList<Iniss2Station>, IReadOnlyList<Iniss2Station>> remembered, ICollection<string> problems)
    {
        ArgumentNullException.ThrowIfNull(dir);
        ArgumentNullException.ThrowIfNull(remembered);
        ArgumentNullException.ThrowIfNull(problems);

        if (selector is not null)
            dir = GrafikonDir(dir);

        if (Iniss2GvdReader.IsStationDir(dir) || Iniss2GvdReader.FindStations(dir) is not { } stations)
            return ([dir], dir);

        if (stations.Count == 0)
        {
            problems.Add(Texts.F(Resources.Error_Iniss2NoStation, dir));
            return null;
        }

        if (selector is not null)
            return Select(stations, selector, dir, problems) is { Count: > 0 } picked ? Selection(picked) : null;

        if (stations.Count == 1)
            return Selection(stations);

        if (IsOneGrafikon(stations) && remembered(stations) is { Count: > 0 } last)
            return Selection(last);

        problems.Add(Texts.F(Resources.Cli_ChooseStations, dir));
        return null;
    }

    /// <summary>
    ///     Načíta stanice z priečinkov, ktoré vrátil výber - stanice INISS2 naraz, inak grafikon INISS 3.39.
    /// </summary>
    /// <param name="dirs">Priečinky staníc, aspoň jeden.</param>
    /// <returns>Načítané stanice.</returns>
    public static GvdStations Load(IReadOnlyList<string> dirs)
    {
        ArgumentNullException.ThrowIfNull(dirs);

        return Iniss2GvdReader.IsStationDir(dirs[0])
            ? Iniss2GvdReader.ReadMany(dirs)
            : new GvdStations(GvdLightReader.Read(dirs[0]));
    }
}
