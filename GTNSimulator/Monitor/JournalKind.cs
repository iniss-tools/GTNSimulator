namespace GTNSimulator.Monitor;

/// <summary>
///     Druh záznamu v denníku správ.
/// </summary>
public enum JournalKind
{
    /// <summary>
    ///     Správa udalosti plánu odoslaná INISSu.
    /// </summary>
    Sent,

    /// <summary>
    ///     Udalosť plánu bez odoslania - posielanie do INISSu je vypnuté.
    /// </summary>
    Logged,

    /// <summary>
    ///     Správu sa nepodarilo odoslať - simulátor nie je pripojený alebo spojenie zlyhalo.
    /// </summary>
    Failed,

    /// <summary>
    ///     Ručná správa odoslaná INISSu (aj hlásenie o prestupe).
    /// </summary>
    Manual,

    /// <summary>
    ///     Ako INISS správu spracoval - riadok jeho logu rozhrania.
    /// </summary>
    Response
}
