using System.Reflection;
using GTNSimulator.XML;
using Microsoft.Extensions.DependencyInjection;
using ToolsCore.Mcp;

namespace GTNSimulator.Mcp;

/// <summary>
///     Server MCP vnútri GTNSimulatora (spoločný server <see cref="McpServerHost" />) - agent číta plán dňa a správy
///     a s povolením zmien ovláda simuláciu cez <see cref="SimulatorAccess" />.
/// </summary>
internal sealed class GtnMcpServer : IMcpServerStatus, IDisposable
{
    /// <summary>
    ///     Pokyny pre agenta pri pripojení.
    /// </summary>
    private const string Instructions =
        "GTNSimulator sends INISS the GTN messages about train movements (the interface of the GTN track equipment): 0802 arrival, "
        + "0803 departure, 0804 train route, 0805 delay reason and 0806 transfer announcement. INISS is the station information system of "
        + "Slovak and Czech railways (departure boards and announcements); INISS 3.39 or the INISS2 server (fewer message types, needs "
        + "the regular time). The simulator opens a timetable (one station, or several stations of an INISS2 timetable), plans a day "
        + "(a seeded random model draws delays, tracks and delay reasons of every train run) and plays it on a virtual clock, sending "
        + "each event when its time comes. Start with get_status; get_station gives tracks and delay reasons, list_trains the timetable, "
        + "list_runs and get_run the planned day with its events and messages. get_messages is the journal of sent messages paired with "
        + "INISS's result from its GTN.LOG; wait_for_messages waits for new records and wait_for_time for the virtual clock instead of "
        + "polling. INISS pairs a message with the "
        + "train by number and time (about -2 h to +18 h around the timetable) and plays announcements by its own clock - only run_now "
        + "(today, speed 1) keeps the virtual time equal to it. What the simulator sends and when is documented at "
        + "https://iniss-tools.fvat.sk/docs/gtnsimulator/spravy/udalosti-a-spravy.";

    /// <summary>
    ///     Pokyny podľa povolenia zmien.
    /// </summary>
    private const string ReadOnlyInstructions = " Changes are made by the user in GTNSimulator.";

    private const string WriteInstructions =
        " Tools that change things act at once like the user in GTNSimulator: open_gvd, connect, plan_day, start_simulation, set_speed, "
        + "jump_to; plan edits (set_run_delay, add_delay, set_run_track, set_delay_reason, suppress_run, revert_run, send_event_now, "
        + "close_track) change only what INISS has not received - what it has is corrected by a follow-up message; send_message sends "
        + "one message outside the plan. Messages reach INISS at once and change its boards and announcements - ask before sending to "
        + "a live INISS. plan_day with until replays a section of the day - with a StationSimulator recording around it this is the "
        + "regression test of the boards. Nothing is saved. A plan with manual changes is replaced only with discardChanges; when the simulator has "
        + "a window open a change is refused with simulator.busy.";

    private readonly McpServerHost _host =
        new(new McpServerDefinition("GTNSimulator", Instructions, ReadOnlyInstructions, WriteInstructions, typeof(GtnMcpServer).Assembly));

    /// <inheritdoc />
    public string? Address => _host.Address;

    /// <inheritdoc />
    public string? Error => _host.Error;

    /// <inheritdoc />
    public McpSettings? Settings => _host.Settings;

    /// <summary>
    ///     Server podľa <paramref name="settings" />: zastaví bežiaci a pri zapnutom nastavení spustí nový. Chybu nehádže -
    ///     je v <see cref="Error" /> (simulátor bez servera funguje ďalej).
    /// </summary>
    /// <param name="simulator">Prístup k simulátoru pre nástroje.</param>
    /// <param name="settings">Nastavenie servera.</param>
    public Task ApplyAsync(SimulatorAccess simulator, GtnMcpSettings settings) =>
        _host.ApplyAsync(settings, services => services.AddSingleton(simulator));

    /// <summary>
    ///     Statické metódy nástrojov GTNSimulatora.
    /// </summary>
    public static IReadOnlyList<MethodInfo> ToolMethods() => McpServerHost.ToolMethods(typeof(GtnMcpServer).Assembly);

    /// <summary>
    ///     Nástroj nič nemení.
    /// </summary>
    public static bool IsReadOnly(MethodInfo method) => McpServerHost.IsReadOnly(method);

    /// <inheritdoc />
    public void Dispose() => _host.Dispose();
}
