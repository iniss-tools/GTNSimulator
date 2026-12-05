using GTNSimulator.Simulation;

namespace GTNSimulator.Monitor;

/// <summary>
///     Jeden záznam denníka správ: odoslaná alebo neodoslaná správa, alebo odpoveď INISSu z jeho logu rozhrania.
/// </summary>
/// <param name="Sequence">Poradie záznamu, rastie od 1.</param>
/// <param name="Time">Kedy záznam vznikol (hodiny počítača).</param>
/// <param name="Kind">Druh záznamu.</param>
/// <param name="Message">Text správy tak, ako ide na drôt.</param>
public sealed record JournalEntry(long Sequence, DateTime Time, JournalKind Kind, string Message)
{
    /// <summary>
    ///     Stanica správy (identifikátor z grafikonu), ak je medzi simulovanými.
    /// </summary>
    public int? Station { get; init; }

    /// <summary>
    ///     Číslo vlaku zo správy.
    /// </summary>
    public string? Train { get; init; }

    /// <summary>
    ///     Udalosť plánu, z ktorej správa vznikla; pri ručnej správe a jej odpovedi nič.
    /// </summary>
    public SimEventKind? Event { get; init; }

    /// <summary>
    ///     Výsledok spracovania podľa INISSu pri odpovedi, chyba odoslania pri neodoslanej správe.
    /// </summary>
    public string? Result { get; init; }

    /// <summary>
    ///     Pri odpovedi, či ju INISS prijal a priradil vlaku.
    /// </summary>
    public bool? Ok { get; init; }

    /// <summary>
    ///     Pri odpovedi poradie odoslanej správy, ku ktorej patrí.
    /// </summary>
    public long? ReplyTo { get; init; }

    /// <summary>
    ///     Pri odpovedi čas zápisu podľa hodín INISSu.
    /// </summary>
    public DateTime? Logged { get; init; }
}
