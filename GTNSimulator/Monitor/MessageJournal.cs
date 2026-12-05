using GTNSimulator.Gtn;
using GTNSimulator.Simulation;

namespace GTNSimulator.Monitor;

/// <summary>
///     Denník správ simulátora pre agenta MCP: čo simulátor INISSu poslal (alebo poslať nemohol) a ako to INISS podľa
///     svojho logu rozhrania spracoval. Odpoveď sa priradí najstaršej odoslanej správe s rovnakým textom, na ktorú ešte
///     odpoveď neprišla. Zapisovať aj čítať sa dá z ľubovoľného vlákna; čakanie na záznam neblokuje vlákno.
/// </summary>
public sealed class MessageJournal
{
    /// <summary>
    ///     Najviac záznamov - staršie sa zahodia, aby celodenný beh nezaplnil pamäť.
    /// </summary>
    public const int Capacity = 5000;

    private readonly object _sync = new();
    private readonly List<JournalEntry> _entries = [];
    // odoslane spravy, na ktorych odpoved sa caka - podla textu spravy
    private readonly Dictionary<string, Queue<JournalEntry>> _waiting = new(StringComparer.Ordinal);
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _last;

    /// <summary>
    ///     Poradie posledného záznamu, 0 = denník je prázdny.
    /// </summary>
    public long Last
    {
        get
        {
            lock (_sync)
                return _last;
        }
    }

    /// <summary>
    ///     Zapíše správu udalosti plánu.
    /// </summary>
    /// <param name="kind">Odoslaná, len zapísaná alebo neodoslaná.</param>
    /// <param name="simEvent">Udalosť plánu.</param>
    /// <param name="message">Text správy.</param>
    /// <param name="error">Prečo sa správa neodoslala.</param>
    /// <returns>Nový záznam.</returns>
    public JournalEntry AddEvent(JournalKind kind, SimEvent simEvent, string message, string? error = null)
    {
        ArgumentNullException.ThrowIfNull(simEvent);

        return Add(kind, message, entry => entry with
        {
            Station = simEvent.Run.Station.StationId,
            Train = TrainOf(message) ?? simEvent.Run.Train.Number,
            Event = simEvent.Kind,
            Result = error
        });
    }

    /// <summary>
    ///     Zapíše ručnú správu.
    /// </summary>
    /// <param name="message">Text správy.</param>
    /// <param name="station">Stanica správy, ak je medzi simulovanými.</param>
    /// <param name="error">Prečo sa správa neodoslala; <see langword="null" /> = odoslaná.</param>
    /// <returns>Nový záznam.</returns>
    public JournalEntry AddManual(string message, int? station, string? error = null) =>
        Add(error is null ? JournalKind.Manual : JournalKind.Failed, message, entry => entry with
        {
            Station = station,
            Train = TrainOf(message),
            Result = error
        });

    /// <summary>
    ///     Zapíše riadok logu rozhrania INISSu a priradí ho odoslanej správe.
    /// </summary>
    /// <param name="response">Riadok logu.</param>
    /// <param name="station">Stanica správy, ak sa riadok nepriradí odoslanej správe - podľa poľa stanice.</param>
    /// <returns>Nový záznam.</returns>
    public JournalEntry AddResponse(GtnLogEntry response, Func<string, int?>? station = null)
    {
        ArgumentNullException.ThrowIfNull(response);

        return Add(JournalKind.Response, response.Message, entry =>
        {
            var sent = _waiting.TryGetValue(response.Message, out var queue) && queue.Count > 0 ? queue.Dequeue() : null;
            var stationId = sent?.Station;
            if (sent is null && station is not null && GtnEncoder.TryDecode(response.Message, out var decoded, out _))
                stationId = station(decoded.StationField);

            return entry with
            {
                Station = stationId,
                Train = sent?.Train ?? TrainOf(response.Message),
                Event = sent?.Event,
                Result = response.Summary,
                Ok = response.Ok,
                ReplyTo = sent?.Sequence,
                Logged = response.Logged
            };
        });
    }

    /// <summary>
    ///     Záznamy po zadanom poradí.
    /// </summary>
    /// <param name="after">Poradie, po ktorom sa záznamy vrátia; 0 = všetky.</param>
    /// <returns>Záznamy v poradí vzniku.</returns>
    public IReadOnlyList<JournalEntry> After(long after)
    {
        lock (_sync)
            return _entries.Where(entry => entry.Sequence > after).ToList();
    }

    /// <summary>
    ///     Počká, kým po zadanom poradí pribudne záznam, ktorý vyhovuje podmienke.
    /// </summary>
    /// <param name="after">Poradie, po ktorom sa záznamy hľadajú.</param>
    /// <param name="match">Podmienka záznamu.</param>
    /// <param name="timeout">Najdlhšie čakanie.</param>
    /// <param name="cancellation">Zrušenie čakania (klient sa odpojil).</param>
    /// <returns>Vyhovujúce záznamy, prázdny zoznam po uplynutí času.</returns>
    public async Task<IReadOnlyList<JournalEntry>> WaitAsync(long after, Func<JournalEntry, bool> match, TimeSpan timeout,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(match);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(timeout);

        while (true)
        {
            Task changed;
            lock (_sync)
            {
                var found = _entries.Where(entry => entry.Sequence > after && match(entry)).ToList();
                if (found.Count > 0)
                    return found;

                changed = _changed.Task;
            }

            try
            {
                await changed.WaitAsync(limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                return [];
            }
        }
    }

    private JournalEntry Add(JournalKind kind, string message, Func<JournalEntry, JournalEntry> fill)
    {
        ArgumentNullException.ThrowIfNull(message);

        TaskCompletionSource changed;
        JournalEntry entry;
        lock (_sync)
        {
            entry = fill(new JournalEntry(++_last, DateTime.Now, kind, message));
            _entries.Add(entry);
            if (_entries.Count > Capacity)
                Trim();

            if (kind is JournalKind.Sent or JournalKind.Manual)
            {
                if (!_waiting.TryGetValue(message, out var queue))
                    _waiting[message] = queue = new Queue<JournalEntry>();
                queue.Enqueue(entry);
            }

            changed = _changed;
            _changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        changed.TrySetResult();
        return entry;
    }

    /// <summary>
    ///     Zahodí najstaršiu pätinu záznamov aj správy, na ktoré odpoveď neprišla (log INISSu sa nesleduje) - naraz, aby sa
    ///     to nerobilo pri každom zápise.
    /// </summary>
    private void Trim()
    {
        _entries.RemoveRange(0, _entries.Count - Capacity + Capacity / 5);
        var first = _entries[0].Sequence;

        foreach (var (message, queue) in _waiting.ToList())
        {
            while (queue.Count > 0 && queue.Peek().Sequence < first)
                queue.Dequeue();
            if (queue.Count == 0)
                _waiting.Remove(message);
        }
    }

    private static string? TrainOf(string message) =>
        GtnEncoder.TryDecode(message, out var decoded, out _) && decoded.TrainNumber.Length > 0 ? decoded.TrainNumber : null;
}
