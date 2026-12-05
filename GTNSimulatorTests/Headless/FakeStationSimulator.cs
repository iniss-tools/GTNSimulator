using GTNSimulator.Net;
using StationSimulator.Contracts.Auth;
using StationSimulator.Contracts.Display;
using StationSimulator.Contracts.Recordings;

namespace GTNSimulatorTests.Headless;

/// <summary>
///     StationSimulator bez siete - zapamätá si volania a poznámku záznamu, porovnanie tabúľ a hlásení vráti nastavené.
/// </summary>
internal sealed class FakeStationSimulator : IStationSimulatorApi
{
    public Uri BaseUri { get; } = new("http://localhost:5470/");

    public MeDto? Me { get; set; }

    public List<RecordingInfoDto> Items { get; } = [];

    public RecorderStatusDto Recorder { get; set; } = new(false, null, null, 0, 0);

    public ReplayStatusDto? Replay { get; set; }

    public RecordingComparisonDto? Comparison { get; set; }

    public long Entries { get; set; } = 10;

    public string NewName { get; set; } = "rec-new";

    public Action? OnStart { get; set; }

    public List<string> Calls { get; } = [];

    public string? StartedNote { get; private set; }

    public (string A, string B)? Compared { get; private set; }

    public Task<MeDto?> GetMeAsync(CancellationToken cancel)
    {
        Calls.Add("me");
        return Task.FromResult(Me);
    }

    public Task<RecordingsDto> GetRecordingsAsync(CancellationToken cancel)
    {
        Calls.Add("list");
        return Task.FromResult(new RecordingsDto(Items.ToArray(), Recorder, Replay));
    }

    public Task<RecorderStatusDto> StartRecordingAsync(string note, CancellationToken cancel)
    {
        Calls.Add("start");
        StartedNote = note;
        OnStart?.Invoke();
        return Task.FromResult(new RecorderStatusDto(true, NewName, DateTimeOffset.Now, 0, 0));
    }

    public Task<RecorderStatusDto> StopRecordingAsync(CancellationToken cancel)
    {
        Calls.Add("stop");
        return Task.FromResult(new RecorderStatusDto(false, NewName, null, Entries, Entries * 10));
    }

    public Task<RecordingComparisonDto> CompareAsync(string a, string b, CancellationToken cancel)
    {
        Calls.Add("compare");
        Compared = (a, b);
        return Task.FromResult(Comparison ?? new RecordingComparisonDto(Side(a), Side(b), []));
    }

    public static RecordingSideDto Side(string name) => new(name, DateTimeOffset.Now, 60, null);

    /// <summary>
    ///     Dohrané hlásenie s nahrávkami od <paramref name="start" /> [s od začiatku záznamu].
    /// </summary>
    public static RecordedAnnouncementDto Announcement(double start, params string[] sounds) =>
        new(start, start + 0.1, AnnouncementResult.Completed, sounds);
}
