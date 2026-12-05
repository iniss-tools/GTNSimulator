using System.ComponentModel;
using System.Xml.Serialization;
using ToolsCore.Tools;

namespace GTNSimulator.XML;

/// <summary>
///     StationSimulator pri regresnom behu - webová adresa a prístupový kľúč jeho API.
/// </summary>
public sealed record StationSimulatorSettings
{
    /// <summary>
    ///     Predvolená adresa simulátora na tomto počítači.
    /// </summary>
    public const string DefaultWebUrl = "http://localhost:5470";

    /// <summary>
    ///     Premenná prostredia s kľúčom - má prednosť pred kľúčom z nastavení (plánovač úloh pod iným účtom, skript).
    /// </summary>
    public const string KeyVariable = "STATIONSIMULATOR_KEY";

    private static readonly byte[] Entropy = "GTNSimulator.StationSimulator.ApiKey"u8.ToArray();

    /// <summary>
    ///     Webová adresa simulátora (jeho API).
    /// </summary>
    [XmlElement("WebUrl"), DefaultValue(DefaultWebUrl)]
    public string WebUrl { get; set; } = DefaultWebUrl;

    /// <summary>
    ///     Prístupový kľúč šifrovaný pre aktuálneho používateľa Windows (DPAPI) - v <c>config.xml</c> nie je čitateľný.
    /// </summary>
    [XmlElement("ApiKey"), DefaultValue("")]
    public string ProtectedApiKey { get; set; } = "";

    /// <summary>
    ///     Prístupový kľúč (<c>Authorization: Bearer</c>), ak simulátor vyžaduje prihlásenie; prázdny = bez kľúča. Kľúč
    ///     uložený iným používateľom alebo na inom počítači sa nedá prečítať - je prázdny.
    /// </summary>
    [XmlIgnore]
    public string ApiKey
    {
        get => UserSecret.Unprotect(ProtectedApiKey, Entropy);
        set => ProtectedApiKey = UserSecret.Protect(value, Entropy);
    }

    /// <summary>
    ///     Kľúč pre beh - z premennej prostredia <see cref="KeyVariable" />, inak z nastavení.
    /// </summary>
    /// <returns>Kľúč, prázdny = bez kľúča.</returns>
    public string EffectiveKey() =>
        Environment.GetEnvironmentVariable(KeyVariable) is { } key && !string.IsNullOrWhiteSpace(key) ? key.Trim() : ApiKey.Trim();
}
