using GTNSimulator.Data;
using GTNSimulator.Simulation;
using System.ComponentModel;
using System.Xml.Serialization;

namespace GTNSimulator.XML;

/// <summary>
///     Model náhody a beh simulácie. Pravdepodobnosti sú v percentách.
/// </summary>
public record SimulationSettings
{
    /// <summary>
    ///     Seed generátora náhody - rovnaký seed a deň dajú rovnaký plán.
    /// </summary>
    [XmlElement("Seed"), DefaultValue(1)]
    public int Seed { get; set; } = 1;

    /// <summary>
    ///     Zrýchlenie virtuálneho času.
    /// </summary>
    [XmlElement("Speed"), DefaultValue(60)]
    public int Speed { get; set; } = 60;

    /// <summary>
    ///     Pravdepodobnosť príchodu načas.
    /// </summary>
    [XmlElement("OnTime"), DefaultValue(75)]
    public int OnTimePercent { get; set; } = 75;

    /// <summary>
    ///     Stredné meškanie meškajúcich vlakov v minútach.
    /// </summary>
    [XmlElement("MeanDelay"), DefaultValue(8)]
    public int MeanDelayMinutes { get; set; } = 8;

    /// <summary>
    ///     Pravdepodobnosť, že vlak dostane inú koľaj než v grafikone.
    /// </summary>
    [XmlElement("TrackChange"), DefaultValue(7)]
    public int TrackChangePercent { get; set; } = 7;

    /// <summary>
    ///     Pravdepodobnosť, že meškajúci vlak dostane dôvod meškania.
    /// </summary>
    [XmlElement("DelayReason"), DefaultValue(60)]
    public int DelayReasonPercent { get; set; } = 60;

    /// <summary>
    ///     Losovať pre každý vlak zvlášť - viď <see cref="SimulationOptions.PerTrainRandom" />.
    /// </summary>
    [XmlElement("PerTrainRandom"), DefaultValue(false)]
    public bool PerTrainRandom { get; set; }

    /// <summary>
    ///     Koľko minút pred príchodom sa stavia vjazdová vlaková cesta.
    /// </summary>
    [XmlElement("EntryRouteLead"), DefaultValue(4)]
    public int EntryRouteLeadMinutes { get; set; } = 4;

    /// <summary>
    ///     Koľko minút pred odchodom sa stavia odchodová vlaková cesta.
    /// </summary>
    [XmlElement("ExitRouteLead"), DefaultValue(2)]
    public int ExitRouteLeadMinutes { get; set; } = 2;

    /// <summary>
    ///     Posielať v odchode traťovú koľaj, aby INISS nastavil udalosť <c>Odj</c> a vlak po odchode zmazal.
    /// </summary>
    [XmlElement("SendLineTrack"), DefaultValue(true)]
    public bool SendLineTrack { get; set; } = true;

    /// <summary>
    ///     Traťová koľaj odchodu.
    /// </summary>
    [XmlElement("LineTrack"), DefaultValue(SimulationOptions.DefaultLineTrack)]
    public string LineTrack { get; set; } = SimulationOptions.DefaultLineTrack;

    /// <summary>
    ///     Nastavenia simulácie podľa nastavení programu.
    /// </summary>
    /// <param name="seed">Seed - z nastavení alebo z príkazového riadka.</param>
    /// <param name="timeFactor">Zrýchlenie času.</param>
    /// <param name="delayReasons">Poradové čísla použiteľných dôvodov meškania stanice.</param>
    /// <param name="stations">Otvorené stanice; <see langword="null" /> = bez grafikonu.</param>
    /// <param name="excludedTracks">Koľaje stanice vylúčené z plánovania v nastaveniach programu.</param>
    /// <returns>Nastavenia simulácie.</returns>
    public SimulationOptions ToOptions(int seed, double timeFactor, IEnumerable<int> delayReasons, GvdStations? stations,
        Func<GvdData, ISet<string>> excludedTracks)
    {
        ArgumentNullException.ThrowIfNull(delayReasons);
        ArgumentNullException.ThrowIfNull(excludedTracks);

        return new SimulationOptions
        {
            Seed = seed,
            TimeFactor = timeFactor,
            PerTrainRandom = PerTrainRandom,
            OnTimeProbability = OnTimePercent / 100.0,
            MeanDelayMinutes = MeanDelayMinutes,
            TrackChangeProbability = TrackChangePercent / 100.0,
            DelayReasonProbability = DelayReasonPercent / 100.0,
            EntryRouteLead = TimeSpan.FromMinutes(EntryRouteLeadMinutes),
            ExitRouteLead = TimeSpan.FromMinutes(ExitRouteLeadMinutes),
            SendLineTrack = SendLineTrack,
            LineTrack = LineTrack,
            DelayReasons = delayReasons.ToList(),
            ExcludedTrackKeys = stations is null ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : excludedTracks(stations.First),
            // pri jednej stanici staci ExcludedTrackKeys - tak ich ma aj scenar
            StationExcludedTrackKeys = stations is { IsMultiple: true }
                ? stations.ToDictionary(station => station.StationId, excludedTracks)
                : new Dictionary<int, ISet<string>>()
        };
    }
}
