using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GTNSimulator.Headless;

/// <summary>
///     Parametre regresného behu v poznámke záznamu StationSimulatora - z nich ďalší beh doplní, čo sa nezadalo, a podľa
///     odtlačkov zistí, či sa zmenil grafikon alebo vylosovaný plán. Poznámka je čitateľný popis a za značkou
///     <see cref="Marker" /> JSON; simulátor prijme najviac <see cref="MaxLength" /> znakov.
/// </summary>
public sealed record RunNote
{
    /// <summary>
    ///     Značka, za ktorou je v poznámke JSON.
    /// </summary>
    public const string Marker = "gtnsim:";

    /// <summary>
    ///     Najdlhšia poznámka, ktorú StationSimulator prijme.
    /// </summary>
    public const int MaxLength = 500;

    private const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // cesty s diakritikou bez \uXXXX - poznamka ma obmedzenu dlzku
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    ///     Verzia formátu.
    /// </summary>
    [JsonPropertyName("v")]
    public int Version { get; init; } = CurrentVersion;

    /// <summary>
    ///     Priečinok grafikonu; pri príliš dlhej poznámke chýba.
    /// </summary>
    [JsonPropertyName("gvd")]
    public string? Gvd { get; init; }

    /// <summary>
    ///     Čísla simulovaných staníc INISS2; pri INISS 3.39 chýba.
    /// </summary>
    [JsonPropertyName("st")]
    public IReadOnlyList<int>? Stations { get; init; }

    /// <summary>
    ///     Súbor scenára dňa, ak sa beh riadil scenárom.
    /// </summary>
    [JsonPropertyName("scn")]
    public string? Scenario { get; init; }

    /// <summary>
    ///     Deň simulácie.
    /// </summary>
    [JsonPropertyName("day")]
    public DateOnly Day { get; init; }

    /// <summary>
    ///     Začiatok záznamu.
    /// </summary>
    [JsonPropertyName("from")]
    public TimeOnly From { get; init; }

    /// <summary>
    ///     Koniec úseku; chýba, ak sa simulovalo do poslednej udalosti dňa.
    /// </summary>
    [JsonPropertyName("until")]
    public TimeOnly? Until { get; init; }

    /// <summary>
    ///     Seed generátora náhody.
    /// </summary>
    [JsonPropertyName("seed")]
    public int Seed { get; init; }

    /// <summary>
    ///     Zrýchlenie času.
    /// </summary>
    [JsonPropertyName("speed")]
    public int Speed { get; init; }

    /// <summary>
    ///     Nábeh pred záznamom [min].
    /// </summary>
    [JsonPropertyName("warmup")]
    public int Warmup { get; init; }

    /// <summary>
    ///     Odtlačok vlakov a časov grafikonu (<see cref="PlanFingerprint.Timetable" />).
    /// </summary>
    [JsonPropertyName("gvdHash")]
    public string? TimetableHash { get; init; }

    /// <summary>
    ///     Odtlačok vylosovaného plánu (<see cref="PlanFingerprint.Plan" />).
    /// </summary>
    [JsonPropertyName("planHash")]
    public string? PlanHash { get; init; }

    /// <summary>
    ///     Verzia GTNSimulatora, ktorý záznam urobil.
    /// </summary>
    [JsonPropertyName("app")]
    public string? App { get; init; }

    /// <summary>
    ///     Poznámka záznamu - popis a JSON. Ak je dlhá, vynechá popis, potom priečinok grafikonu a scenár, nakoniec
    ///     stanice.
    /// </summary>
    /// <param name="title">Čitateľný popis pred JSON (napríklad grafikon a úsek dňa).</param>
    /// <returns>Poznámka najviac <see cref="MaxLength" /> znakov.</returns>
    public string Format(string title)
    {
        ArgumentNullException.ThrowIfNull(title);

        var json = Marker + JsonSerializer.Serialize(this, Json);
        var note = $"{title} {json}";
        if (note.Length <= MaxLength)
            return note;

        if (json.Length <= MaxLength)
            return json;

        json = Marker + JsonSerializer.Serialize(this with { Gvd = null, Scenario = null }, Json);
        // bez ciest sa nezmesti len dlhy zoznam stanic
        return json.Length <= MaxLength ? json : Marker + JsonSerializer.Serialize(this with { Gvd = null, Scenario = null, Stations = null }, Json);
    }

    /// <summary>
    ///     Parametre z poznámky záznamu.
    /// </summary>
    /// <param name="note">Poznámka záznamu.</param>
    /// <returns>Parametre, alebo <see langword="null" />, ak záznam nevznikol regresným behom alebo má neznámy formát.</returns>
    public static RunNote? TryParse(string? note)
    {
        var start = note?.IndexOf(Marker, StringComparison.Ordinal) ?? -1;
        if (start < 0)
            return null;

        try
        {
            var parsed = JsonSerializer.Deserialize<RunNote>(note![(start + Marker.Length)..], Json);
            return parsed is { Version: CurrentVersion } ? parsed : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
