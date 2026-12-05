using System.Text.Json;
using GTNSimulator.Data;
using GTNSimulator.Properties;
using GTNSimulator.Simulation;
using GTNSimulator.Tools;
using Serilog;
using ToolsCore.Tools;

namespace GTNSimulator;

internal sealed partial class FMain
{
    private async void SaveScenario()
    {
        if (_stations is null || _engine?.Runs is null)
            return;

        sfdScenario.Filter = Resources.Main_ScenarioFilter;
        sfdScenario.FileName = Texts.F(Resources.Main_ScenarioFileName, ScenarioName(_stations), _engine.Day);
        // okno je po zatvoreni dialogu volne skor, nez dialog dobehne - grafikon alebo plan sa medzitym mohol zmenit
        if (await sfdScenario.ShowDialogAsync(this) != DialogResult.OK || IsDisposed || _stations is null || _engine?.Runs is null)
            return;

        var scenario = DayScenario.Capture(_stations, _engine.Day, _engine.PlannedFrom, _engine.Options, _engine.Runs);

        try
        {
            ScenarioFile.Write(sfdScenario.FileName, scenario);
            AppendLog(LogKind.Info, Texts.F(Resources.Log_ScenarioSaved, sfdScenario.FileName, scenario.Changes.Count));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error(e, "Scenar {File} sa nepodarilo ulozit", sfdScenario.FileName);
            AppendLog(LogKind.Error, Texts.F(Resources.Log_ScenarioFailed, e.Message));
        }
    }

    /// <summary>
    ///     Názov scenára v názve súboru - stanica, pri viacerých staniciach grafikon a ich počet.
    /// </summary>
    private static string ScenarioName(GvdStations stations) => stations.IsMultiple
        ? Texts.F(Resources.Main_ScenarioStationsName, stations.Iniss2!.Group, StationsText(stations.Count))
        : stations.First.Info.ThisStation.Name;

    private async void OpenScenario()
    {
        if (_stations is null)
            return;

        ofdScenario.Filter = Resources.Main_ScenarioFilter;
        if (await ofdScenario.ShowDialogAsync(this) != DialogResult.OK || IsDisposed || !ConfirmDiscardChanges())
            return;

        OpenScenario(ofdScenario.FileName, true);
    }

    /// <summary>
    ///     Otvorí scenár dňa zo súboru - naplánuje jeho deň a použije ručné zmeny.
    /// </summary>
    /// <param name="path">Súbor scenára.</param>
    /// <param name="switchStations">Ak sa scenár týka iných staníc otvoreného grafikonu INISS2, načítať jeho stanice.</param>
    private void OpenScenario(string path, bool switchStations)
    {
        if (_stations is null)
            return;

        DayScenario scenario;
        try
        {
            scenario = ScenarioFile.Read(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            Log.Error(e, "Scenar {File} sa nepodarilo nacitat", path);
            AppendLog(LogKind.Error, Texts.F(Resources.Log_ScenarioFailed, e.Message));
            return;
        }

        var ids = scenario.StationIds;
        if (switchStations && ids.Count > 0 && !HasStations(ids) && _stations.IsIniss2)
            LoadScenarioStations(ids);

        if (_stations is not { } stations)
            return;

        if (ids.Count > 0 && !HasStations(ids))
            AppendLog(LogKind.Warning, ids.Count == 1 && !stations.IsMultiple
                ? Texts.F(Resources.Log_ScenarioOtherStation, ids[0], stations.First.StationId)
                : Texts.F(Resources.Log_ScenarioOtherStations, string.Join(", ", ids), string.Join(", ", stations.Select(station => station.StationId))));

        var day = scenario.Day.ToDateTime(TimeOnly.MinValue);
        var from = day + scenario.From.ToTimeSpan();
        var options = scenario.ToOptions(UsableReasons().Select(reason => reason.Number), SelectedSpeed);
        options.SendLineTrack = Config.Simulation.SendLineTrack;
        options.LineTrack = Config.Simulation.LineTrack;

        // stanica, ktora v scenari nie je, ma vylucene kolaje z nastaveni - okrem starej jednej stanice, ktora berie scenar
        foreach (var station in stations)
        {
            if (scenario.ExcludedTracksOf(station.StationId) is { } keys)
                options.StationExcludedTrackKeys[station.StationId] = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
            else if (stations.IsMultiple || scenario.Stations is not null)
                options.StationExcludedTrackKeys[station.StationId] = ExcludedTracks(station);
        }

        var failed = new List<(RunChange Change, PlanEditError Error)>();
        if (!Plan(day, from, options, (runs, context) => failed.AddRange(scenario.Apply(runs, context))))
            return;

        dtpDay.Value = day;
        dtpFrom.Value = from;

        // zmeny stanic, ktore sa nesimuluju, staci spocitat
        var otherStations = failed.Count(item => item.Change.Station is { } id && !HasStation(id));
        if (otherStations > 0)
            AppendLog(LogKind.Warning, Texts.F(Resources.Log_ScenarioOtherStationChanges, otherStations));

        foreach (var (change, error) in failed.Where(item => item.Change.Station is not { } id || HasStation(id)))
            AppendLog(LogKind.Warning, Texts.F(Resources.Log_EditFailed, ChangeName(change),
                error == PlanEditError.NotPending ? Resources.Log_ScenarioTrainMissing : Texts.Of(error)));

        AppendLog(LogKind.Info, Texts.F(Resources.Log_ScenarioOpened, path, scenario.Changes.Count - failed.Count));
    }

    /// <summary>
    ///     Stanice scenára zo súboru pre štart programu - načítajú sa namiesto naposledy vybraných.
    /// </summary>
    /// <param name="path">Súbor scenára z príkazového riadka.</param>
    /// <returns>Výber staníc, alebo <see langword="null" />, ak scenár nie je alebo sa nedá prečítať.</returns>
    private static StationSelector? ScenarioStations(string? path)
    {
        if (path is null || !File.Exists(path))
            return null;

        try
        {
            return ScenarioFile.Read(path).StationIds is { Count: > 0 } ids ? StationSelector.Of(ids) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // chybu ohlasi az otvorenie scenara
            return null;
        }
    }

    /// <summary>
    ///     Načíta stanice scenára z otvoreného grafikonu INISS2, ak je v ňom aspoň jedna. Nenájdené stanice ohlási.
    /// </summary>
    private void LoadScenarioStations(IReadOnlyList<int> ids)
    {
        if (_gvdDir is null)
            return;

        var dir = GrafikonDir(_gvdDir);
        var selector = StationSelector.Of(ids);

        try
        {
            if (Iniss2GvdReader.FindStations(dir) is not { } stations || selector.Select(stations, new List<string>()).Count == 0)
                return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException)
        {
            Log.Error(e, "Stanice grafikonu {Directory} sa nepodarilo zistit", dir);
            return;
        }

        // rucne zmeny uz potvrdilo otvorenie scenara
        if (LoadStations(dir, false, selector, false) && _stations is { } loaded)
            AppendLog(LogKind.Info, Texts.F(Resources.Log_ScenarioStations, string.Join(", ", loaded.Select(StationName))));
    }

    /// <summary>
    ///     Simulujú sa práve stanice scenára.
    /// </summary>
    private bool HasStations(IReadOnlyList<int> ids) =>
        _stations is { } stations && stations.Select(station => station.StationId).ToHashSet().SetEquals(ids);

    /// <summary>
    ///     Stanica sa simuluje.
    /// </summary>
    private bool HasStation(int id) => _stations?.Any(station => station.StationId == id) == true;

    /// <summary>
    ///     Vlak zmeny v zázname - pri viacerých staniciach aj so stanicou.
    /// </summary>
    private string ChangeName(RunChange change) =>
        IsMultiStation && change.Station is { } id && _stations!.FirstOrDefault(station => station.StationId == id) is { } station
            ? Texts.F(Resources.Main_RunAtStation, change.Train, StationName(station))
            : change.Train;
}
