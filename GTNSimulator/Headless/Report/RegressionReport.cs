namespace GTNSimulator.Headless.Report;

/// <summary>
///     Výsledok regresného behu pre konzolu, súbor <c>--report</c> a návratový kód.
/// </summary>
public sealed record RegressionReport
{
    /// <summary>
    ///     Výsledok.
    /// </summary>
    public RegressionResult Result { get; init; }

    /// <summary>
    ///     Chyba, pre ktorú beh skončil (<see cref="RegressionResult.Failed" />).
    /// </summary>
    public string? Error { get; init; }

    /// <summary>
    ///     Parametre behu, ako sú v poznámke nového záznamu.
    /// </summary>
    public RunNote? Parameters { get; init; }

    /// <summary>
    ///     Názov nového záznamu v StationSimulatore.
    /// </summary>
    public string? Recording { get; init; }

    /// <summary>
    ///     Názov základného záznamu.
    /// </summary>
    public string? Baseline { get; init; }

    /// <summary>
    ///     Odkaz na porovnanie vo webe StationSimulatora.
    /// </summary>
    public string? CompareUrl { get; init; }

    /// <summary>
    ///     Plán dňa v porovnaní so základom.
    /// </summary>
    public PlanMatch Plan { get; init; }

    /// <summary>
    ///     Počet odoslaných správ GTN.
    /// </summary>
    public int Sent { get; init; }

    /// <summary>
    ///     Počet správ, ktoré INISS podľa GTN.LOG odmietol.
    /// </summary>
    public int Rejected { get; init; }

    /// <summary>
    ///     Počet porovnaných tabúľ.
    /// </summary>
    public int BoardCount { get; init; }

    /// <summary>
    ///     Tabule, ktoré sa od základu líšia.
    /// </summary>
    public IReadOnlyList<BoardReport> Boards { get; init; } = [];

    /// <summary>
    ///     Počet porovnaných postupností hlásení - kanálov ústrední AK Signal a front rozhlasu vzdialeného INISSu.
    /// </summary>
    public int AnnouncementCount { get; init; }

    /// <summary>
    ///     Kanály a fronty, ktorých hlásenia sa od základu líšia.
    /// </summary>
    public IReadOnlyList<AnnouncementReport> Announcements { get; init; } = [];

    /// <summary>
    ///     Upozornenia behu (iné parametre ako základ, odmietnuté správy, zrýchlenie).
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>
    ///     Návratový kód programu: 0 bez rozdielov alebo nový základ, 1 rozdiely, 2 chyba.
    /// </summary>
    public int ExitCode => Result switch
    {
        RegressionResult.Recorded or RegressionResult.Same => 0,
        RegressionResult.Different => 1,
        _ => 2
    };
}
