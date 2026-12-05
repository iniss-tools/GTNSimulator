using StationSimulator.Contracts.Display;

namespace GTNSimulator.Headless.Report;

/// <summary>
///     Hlásenie v jednom zázname. Porovnávajú sa nahrávky s pauzami, titulok, okruh a hodnota; čas a výsledok sú len
///     na ukážku.
/// </summary>
/// <param name="Offset">Začiatok od začiatku záznamu [s].</param>
/// <param name="Time">Virtuálny čas simulácie, ktorý tomu zodpovedá.</param>
/// <param name="Result">Ako hlásenie skončilo.</param>
/// <param name="Sounds">Nahrávky v poradí; prázdne = zvuk hrá server sám (AKSIGNAL).</param>
public sealed record AnnouncementStateReport(double Offset, DateTime Time, AnnouncementResult Result, IReadOnlyList<string> Sounds)
{
    /// <summary>
    ///     Ticho pred a po každej nahrávke v poradí zvukov; <see langword="null" /> = nahrávky idú hneď po sebe.
    /// </summary>
    public IReadOnlyList<SoundPauseDto>? Pauses { get; init; }

    /// <summary>
    ///     Titulok hlásenia vzdialeného INISSu.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    ///     Okruh hlásenia vzdialeného INISSu.
    /// </summary>
    public string? Circuit { get; init; }

    /// <summary>
    ///     Hodnota zapnutia rozhlasu AKSIGNAL.
    /// </summary>
    public int? Value { get; init; }
}
