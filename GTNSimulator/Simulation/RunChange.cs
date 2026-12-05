using System.Text.Json.Serialization;

namespace GTNSimulator.Simulation;

/// <summary>
///     Ručná zmena jednej jazdy - len hodnoty, ktoré sa líšia od vylosovaných.
/// </summary>
public sealed record RunChange
{
    /// <summary>
    ///     Číslo vlaku. V jednej stanici simulátor posiela na jedno číslo len jednu jazdu, takže jazdu jednoznačne určuje.
    /// </summary>
    [JsonPropertyName("train")]
    public string Train { get; init; } = "";

    /// <summary>
    ///     Identifikátor stanice jazdy - len v scenári viacerých staníc.
    /// </summary>
    [JsonPropertyName("station")]
    public int? Station { get; init; }

    /// <summary>
    ///     Plánovaný príchod jazdy do stanice, ak vlak v stanici nezačína, inak plánovaný odchod - len v scenári
    ///     viacerých staníc. Rozlíši jazdy toho istého vlaku v stanici, napríklad nočného vlaku dvakrát za deň.
    /// </summary>
    [JsonPropertyName("planned")]
    public DateTime? Planned { get; init; }

    /// <summary>
    ///     Meškanie na príchode v sekundách.
    /// </summary>
    [JsonPropertyName("arrivalDelay")]
    public int? ArrivalDelaySeconds { get; init; }

    /// <summary>
    ///     Meškanie na odchode v sekundách.
    /// </summary>
    [JsonPropertyName("departureDelay")]
    public int? DepartureDelaySeconds { get; init; }

    /// <summary>
    ///     Kľúč koľaje.
    /// </summary>
    [JsonPropertyName("track")]
    public string? Track { get; init; }

    /// <summary>
    ///     Dôvod meškania, nula = bez dôvodu.
    /// </summary>
    [JsonPropertyName("delayReason")]
    public int? DelayReason { get; init; }

    /// <summary>
    ///     O vlaku sa neposielajú správy.
    /// </summary>
    [JsonPropertyName("suppressed")]
    public bool Suppressed { get; init; }

    /// <summary>
    ///     Zmena jazdy oproti tomu, čo vylosoval plánovač.
    /// </summary>
    /// <param name="run">Jazda vlaku.</param>
    /// <returns>Zmena.</returns>
    public static RunChange Of(TrainRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        var drawn = run.Drawn;

        return new RunChange
        {
            Train = run.Train.Number,
            ArrivalDelaySeconds = run.ArrivalDelay == drawn.ArrivalDelay ? null : (int)run.ArrivalDelay.TotalSeconds,
            DepartureDelaySeconds = run.DepartureDelay == drawn.DepartureDelay ? null : (int)run.DepartureDelay.TotalSeconds,
            Track = ReferenceEquals(run.Track, drawn.Track) ? null : run.Track.Key,
            DelayReason = run.DelayReason == drawn.DelayReason ? null : run.DelayReason,
            Suppressed = run.Suppressed
        };
    }

    /// <summary>
    ///     Zmena jazdy v scenári viacerých staníc - aj so stanicou a plánovaným časom.
    /// </summary>
    /// <param name="run">Jazda vlaku.</param>
    /// <returns>Zmena.</returns>
    public static RunChange AtStation(TrainRun run) =>
        Of(run) with { Station = run.Station.StationId, Planned = run.FirstPlanned };

    /// <summary>
    ///     Zmena patrí jazde. Bez stanice v zmene rozhoduje <paramref name="station" />, bez plánovaného času stačí číslo vlaku.
    /// </summary>
    /// <param name="run">Jazda vlaku.</param>
    /// <param name="station">Stanica zmeny bez vlastnej stanice, <see langword="null" /> = ktorákoľvek.</param>
    /// <returns><see langword="true" />, ak ide o ten istý vlak v tej istej stanici.</returns>
    internal bool Matches(TrainRun run, int? station) =>
        run.Train.Number == Train && ((Station ?? station) is not { } id || run.Station.StationId == id);

    /// <summary>
    ///     Prenesie zmenu na jazdu. Koľaj a dôvod idú pred meškaniami, meškanie na odchode až po príchode, aby sa
    ///     nevrátilo posunom príchodu.
    /// </summary>
    internal PlanEditError ApplyTo(TrainRun run, PlanEditContext context)
    {
        var error = PlanEditError.None;

        if (Track is not null)
        {
            var track = run.Station.Tracks.FirstOrDefault(candidate => candidate.Key == Track);
            error = Worst(error, track is null ? PlanEditError.TrackUnusable : PlanEditing.SetTrack(run, track, context));
        }

        if (DelayReason is { } reason)
            error = Worst(error, PlanEditing.SetDelayReason(run, reason, context));

        if (ArrivalDelaySeconds is { } arrival)
            error = Worst(error, PlanEditing.SetArrivalDelay(run, TimeSpan.FromSeconds(arrival), context));

        if (DepartureDelaySeconds is { } departure)
            error = Worst(error, PlanEditing.SetDepartureDelay(run, TimeSpan.FromSeconds(departure), context));

        if (Suppressed)
            error = Worst(error, PlanEditing.SetSuppressed(run, true, context));

        return error;
    }

    private static PlanEditError Worst(PlanEditError current, PlanEditError next) => current == PlanEditError.None ? next : current;
}
