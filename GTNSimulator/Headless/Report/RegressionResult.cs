using System.Text.Json.Serialization;

namespace GTNSimulator.Headless.Report;

/// <summary>
///     Výsledok regresného behu - určuje návratový kód programu.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<RegressionResult>))]
public enum RegressionResult
{
    /// <summary>
    ///     Záznam vznikol bez porovnania - nový základ (kód 0).
    /// </summary>
    [JsonStringEnumMemberName("recorded")] Recorded,

    /// <summary>
    ///     Tabule ukazovali a rozhlas hlásil to isté ako v základe (kód 0).
    /// </summary>
    [JsonStringEnumMemberName("same")] Same,

    /// <summary>
    ///     Tabule alebo hlásenia sa od základu líšia (kód 1).
    /// </summary>
    [JsonStringEnumMemberName("different")] Different,

    /// <summary>
    ///     Beh sa nepodaril alebo ho obsluha prerušila (kód 2).
    /// </summary>
    [JsonStringEnumMemberName("failed")] Failed
}
