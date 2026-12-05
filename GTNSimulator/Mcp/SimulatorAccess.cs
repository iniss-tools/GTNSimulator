using GTNSimulator.Monitor;
using ModelContextProtocol;

namespace GTNSimulator.Mcp;

/// <summary>
///     Prístup nástrojov MCP k simulátoru: každé čítanie aj zmena beží na vlákne hlavného okna, kde stav mení aj
///     používateľ, takže nástroj nikdy nevidí polovičnú zmenu. Bez okna (<paramref name="owner" /> null, testy) volá
///     hostiteľa priamo. Denník správ je bezpečný z každého vlákna - čakanie naň okno neblokuje.
/// </summary>
internal sealed class SimulatorAccess(ISimulatorHost host, Control? owner)
{
    /// <summary>
    ///     Denník správ a odpovedí INISSu.
    /// </summary>
    public MessageJournal Journal { get; } = host.Journal;

    /// <summary>
    ///     Výsledok <paramref name="read" /> nad simulátorom z vlákna okna.
    /// </summary>
    public Task<T> ReadAsync<T>(Func<ISimulatorHost, T> read)
    {
        ArgumentNullException.ThrowIfNull(read);

        if (owner is null)
            return Task.FromResult(read(host));

        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (owner.IsDisposed || !owner.IsHandleCreated)
        {
            result.SetException(new McpException("simulator.closed: GTNSimulator is closing."));
            return result.Task;
        }

        try
        {
            owner.BeginInvoke(() =>
            {
                try
                {
                    result.SetResult(read(host));
                }
                catch (Exception e)
                {
                    result.SetException(e);
                }
            });
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            result.TrySetException(new McpException("simulator.closed: GTNSimulator is closing."));
        }

        return result.Task;
    }

    /// <summary>
    ///     Zmena simulátora z vlákna okna - len keď v okne nie je otvorený dialóg.
    /// </summary>
    public Task<T> WriteAsync<T>(Func<ISimulatorHost, T> write)
    {
        ArgumentNullException.ThrowIfNull(write);

        return ReadAsync(simulator =>
        {
            simulator.EnsureIdle();
            return write(simulator);
        });
    }
}
