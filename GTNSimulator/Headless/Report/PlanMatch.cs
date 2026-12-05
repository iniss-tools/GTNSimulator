using System.Text.Json.Serialization;

namespace GTNSimulator.Headless.Report;

/// <summary>
///     Plán dňa v porovnaní so základom - pomôže vysvetliť, odkiaľ sú rozdiely na tabuliach.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<PlanMatch>))]
public enum PlanMatch
{
    /// <summary>
    ///     Nedá sa určiť - bez porovnania alebo základ nemá odtlačky.
    /// </summary>
    [JsonStringEnumMemberName("unknown")] Unknown,

    /// <summary>
    ///     Grafikon aj vylosovaný plán sú rovnaké - rozdiely spôsobil INISS.
    /// </summary>
    [JsonStringEnumMemberName("same")] Same,

    /// <summary>
    ///     Grafikon je rovnaký, vylosovaný plán iný (seed, nastavenia modelu, vylúčené koľaje, scenár).
    /// </summary>
    [JsonStringEnumMemberName("planDiffers")] PlanDiffers,

    /// <summary>
    ///     Zmenil sa grafikon.
    /// </summary>
    [JsonStringEnumMemberName("timetableDiffers")] TimetableDiffers
}
