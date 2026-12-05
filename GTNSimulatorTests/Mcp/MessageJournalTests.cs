using GTNSimulator.Data;
using GTNSimulator.Monitor;
using GTNSimulator.Simulation;

namespace GTNSimulatorTests.Mcp;

/// <summary>
///     Denník správ pre agenta: odpoveď INISSu patrí najstaršej odoslanej správe s rovnakým textom, čakanie sa prebudí
///     novým záznamom a starý záznam sa zahodí.
/// </summary>
[TestClass]
public sealed class MessageJournalTests
{
    public TestContext TestContext { get; set; } = null!;

    private static SimEvent Arrival()
    {
        var options = new SimulationOptions { Seed = 5, OnTimeProbability = 1.0, TrackChangeProbability = 0.0 };
        var runs = new DayPlanner(new GvdStations(SimulationFixture.Gvd), options).Plan(SimulationFixture.FirstDay);
        return runs.Single(run => run.Train.Number == "2005").Events.Single(simEvent => simEvent.Kind == SimEventKind.Arrival);
    }

    [TestMethod]
    public void Odpoved_PatriNajstarsejRovnakejSprave()
    {
        var journal = new MessageJournal();
        var arrival = Arrival();
        const string wire = "08026136002005  01011015003   ";

        var first = journal.AddEvent(JournalKind.Sent, arrival, wire);
        var second = journal.AddManual(wire, 5461360);
        journal.AddEvent(JournalKind.Logged, arrival, "08036136002005  01011017003   ");
        var answer = journal.AddResponse(new GtnLogEntry(new DateTime(2024, 1, 1, 10, 15, 2), wire, "OK"));
        var again = journal.AddResponse(new GtnLogEntry(new DateTime(2024, 1, 1, 10, 15, 3), wire, "Chyba: vlak nenajdeny"));
        var other = journal.AddResponse(new GtnLogEntry(new DateTime(2024, 1, 1, 10, 16, 0), "08026139992005  01011016003   ", "OK"),
            field => field == "613999" ? 42 : null);

        Assert.AreEqual(first.Sequence, answer.ReplyTo);
        Assert.AreEqual("2005", answer.Train);
        Assert.AreEqual(SimEventKind.Arrival, answer.Event);
        Assert.AreEqual(5461360, answer.Station);
        Assert.IsTrue(answer.Ok);
        Assert.AreEqual(second.Sequence, again.ReplyTo, "druha odpoved patri rucnej sprave");
        Assert.IsFalse(again.Ok);
        Assert.IsNull(other.ReplyTo, "sprava odinakial");
        Assert.AreEqual(42, other.Station, "stanica podla pola stanice");
        Assert.AreEqual("2005", other.Train);
        Assert.AreEqual(6, journal.Last);
        Assert.HasCount(3, journal.After(3));
    }

    [TestMethod]
    public async Task Cakanie_PrebudiNovyZaznamAleboVyprsi()
    {
        var journal = new MessageJournal();
        journal.AddManual("0802 stara", null);

        var waiting = journal.WaitAsync(journal.Last, entry => entry.Kind == JournalKind.Manual, TimeSpan.FromSeconds(10), TestContext.CancellationToken);
        Assert.IsFalse(waiting.IsCompleted);
        journal.AddManual("0802 neodoslana", null, "Not connected to INISS.");
        Assert.IsFalse(waiting.IsCompleted, "neodoslana sprava je Failed, nie Manual");
        journal.AddManual("0802 nova", null);
        var found = await waiting.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);

        Assert.AreEqual("0802 nova", found.Single().Message);
        Assert.IsEmpty(await journal.WaitAsync(journal.Last, _ => true, TimeSpan.FromMilliseconds(50), TestContext.CancellationToken));
    }

    [TestMethod]
    public void Kapacita_ZahodiNajstarsieZaznamy()
    {
        var journal = new MessageJournal();
        for (var i = 0; i <= MessageJournal.Capacity; i++)
            journal.AddManual("0802 " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), null);

        var kept = journal.After(0);
        Assert.IsLessThanOrEqualTo(MessageJournal.Capacity, kept.Count);
        Assert.AreEqual(MessageJournal.Capacity + 1, kept[^1].Sequence);
        // na zahodenu spravu sa odpoved uz nepriradi
        Assert.IsNull(journal.AddResponse(new GtnLogEntry(DateTime.Now, "0802 0", "OK")).ReplyTo);
    }
}
