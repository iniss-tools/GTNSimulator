using GTNSimulator.Data;
using GTNSimulator.Monitor;
using GTNSimulator.Simulation;

namespace GTNSimulator.Mcp;

/// <summary>
///     Hlavné okno simulátora pre nástroje MCP: stav, ktorý okno drží, a operácie, ktoré okrem simulácie obnovia aj
///     zobrazenie a záznam v okne. Všetko sa volá na vlákne okna (<see cref="SimulatorAccess" />). Operácie sa nepýtajú
///     a nič neukladajú do nastavení programu - čo platí len pre beh, ostáva v okne.
/// </summary>
internal interface ISimulatorHost
{
    /// <summary>
    ///     Načítané stanice grafikonu, alebo <see langword="null" />.
    /// </summary>
    GvdStations? Stations { get; }

    /// <summary>
    ///     Otvorený priečinok - grafikon INISS 3.39, stanica alebo grafikon INISS2.
    /// </summary>
    string? GvdDirectory { get; }

    /// <summary>
    ///     Jadro simulácie, kým je deň naplánovaný.
    /// </summary>
    SimulationEngine? Engine { get; }

    /// <summary>
    ///     Spojenie s INISSom: či je pripojený, kam a kam by sa pripojil.
    /// </summary>
    (bool Connected, string Host, int Port) Connection { get; }

    /// <summary>
    ///     Udalosti plánu sa posielajú INISSu; inak sa len zapíšu do záznamu.
    /// </summary>
    bool SendToIniss { get; }

    /// <summary>
    ///     Počet odoslaných správ od naplánovania dňa.
    /// </summary>
    int SentCount { get; }

    /// <summary>
    ///     Sledovaný log rozhrania INISSu, alebo <see langword="null" />, ak sa nesleduje alebo sa nenašiel.
    /// </summary>
    string? GtnLogPath { get; }

    /// <summary>
    ///     Denník správ a odpovedí INISSu.
    /// </summary>
    MessageJournal Journal { get; }

    /// <summary>
    ///     Dôvody meškania zo zvukovej banky stanice (INISS 3.39).
    /// </summary>
    IReadOnlyList<DelayReason> DelayReasons { get; }

    /// <summary>
    ///     Koľaje stanice vylúčené z plánovania.
    /// </summary>
    ISet<string> ExcludedTracks(GvdData station);

    /// <summary>
    ///     Posledná odpoveď INISSu na správu jazdy z jeho logu.
    /// </summary>
    GtnLogEntry? Response(TrainRun run);

    /// <summary>
    ///     Ak sa teraz nedá meniť (otvorený dialóg), hodí <see cref="ModelContextProtocol.McpException" /> s kódom
    ///     <c>simulator.busy</c> - dialóg by po potvrdení pracoval so starým plánom.
    /// </summary>
    void EnsureIdle();

    /// <summary>
    ///     Zapíše do záznamu okna, čo agent urobil.
    /// </summary>
    void Report(string text);

    /// <summary>
    ///     Pripojí sa k INISSu.
    /// </summary>
    /// <returns>Chyba, alebo <see langword="null" />.</returns>
    string? Connect();

    /// <summary>
    ///     Zatvorí spojenie s INISSom.
    /// </summary>
    void Disconnect();

    /// <summary>
    ///     Načíta grafikon bez otázok; doterajší plán sa zahodí.
    /// </summary>
    /// <param name="directory">Priečinok grafikonu INISS 3.39, stanice alebo grafikonu INISS2.</param>
    /// <param name="stations">Stanice grafikonu INISS2 (číslo alebo názov priečinka); <see langword="null" /> = naposledy
    ///     vybrané alebo jediná stanica.</param>
    /// <returns>Chyba, alebo <see langword="null" />.</returns>
    string? OpenGvd(string directory, IReadOnlyList<string>? stations);

    /// <summary>
    ///     Nastavenia simulácie podľa nastavení programu a aktuálnej rýchlosti.
    /// </summary>
    SimulationOptions CreateOptions();

    /// <summary>
    ///     Naplánuje deň; doterajší plán sa zahodí.
    /// </summary>
    /// <returns>Chyba, alebo <see langword="null" />.</returns>
    string? Plan(DateTime day, DateTime from, SimulationOptions options, Action<IReadOnlyList<TrainRun>, PlanEditContext>? prepare);

    /// <summary>
    ///     Spustí beh naplánovaného dňa.
    /// </summary>
    void Start();

    /// <summary>
    ///     Pozastaví beh.
    /// </summary>
    void Pause();

    /// <summary>
    ///     Zastaví beh a vráti čas na začiatok plánu.
    /// </summary>
    void Stop();

    /// <summary>
    ///     Presunie virtuálny čas; udalosti medzi tým sa preskočia.
    /// </summary>
    void JumpTo(DateTime time);

    /// <summary>
    ///     Aktuálne zrýchlenie času.
    /// </summary>
    int Speed { get; }

    /// <summary>
    ///     Nastaví zrýchlenie času z ponuky okna.
    /// </summary>
    /// <param name="speed">Požadované zrýchlenie.</param>
    /// <returns>Zrýchlenie, ktoré sa použilo (najbližšie vyššie z ponuky).</returns>
    int SetSpeed(int speed);

    /// <summary>
    ///     Pošle správu INISSu mimo plánu a zapíše ju do záznamu aj denníka.
    /// </summary>
    /// <param name="text">Text správy.</param>
    /// <returns>Chyba, alebo <see langword="null" />.</returns>
    string? Send(string text);
}
