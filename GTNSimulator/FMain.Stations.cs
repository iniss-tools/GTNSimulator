using GTNSimulator.Data;
using GTNSimulator.Properties;
using GTNSimulator.Simulation;
using ToolsCore.Tools;

namespace GTNSimulator;

/// <summary>
///     Viac staníc servera INISS2 naraz - filter stanice v tabuľke a aktuálna stanica pre diagram, koľaje, výluku
///     a ručnú správu.
/// </summary>
internal sealed partial class FMain
{
    // null = vsetky stanice
    private GvdData? _stationFilter;
    private bool _stationFilterUpdating;

    /// <summary>
    ///     Po načítaní grafikonu - filter staníc a stĺpec Stanica len pri viacerých staniciach.
    /// </summary>
    private void InitStations()
    {
        _stationFilter = null;

        _stationFilterUpdating = true;
        tscbStation.Items.Clear();
        if (_stations is { IsMultiple: true } stations)
        {
            tscbStation.Items.Add(Resources.Main_AllStations);
            foreach (var station in stations)
                tscbStation.Items.Add(StationName(station));
            tscbStation.SelectedIndex = 0;
        }

        _stationFilterUpdating = false;

        tslStation.Visible = IsMultiStation;
        tscbStation.Visible = IsMultiStation;
        UpdateStationColumn();
    }

    /// <summary>
    ///     Stĺpec Stanica je vidno len pri viacerých staniciach - pri jednej by mal vo všetkých riadkoch to isté.
    /// </summary>
    private void UpdateStationColumn()
    {
        cStation.Visible = IsMultiStation;
        dgvPlan.FillLastVisibleColumn();
    }

    private void tscbStation_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_stationFilterUpdating || _stations is null)
            return;

        var index = tscbStation.SelectedIndex - 1;
        _stationFilter = index >= 0 && index < _stations.Count ? _stations[index] : null;

        ApplyFilter();
        if (_stationFilter is { } station)
            SetCurrentStation(station);

        UpdateCommandStates();
    }

    /// <summary>
    ///     Jazda patrí stanici filtra (bez filtra každá).
    /// </summary>
    private bool InStationFilter(GvdData? station) => _stationFilter is null || ReferenceEquals(station, _stationFilter);

    /// <summary>
    ///     Zmení stanicu, ktorej sa týka diagram, koľaje, výluka a ručná správa.
    /// </summary>
    private void SetCurrentStation(GvdData station)
    {
        if (ReferenceEquals(_station, station))
            return;

        _station = station;
        ResetDiagram();
        FillManualStation();
        UpdateStatus();
    }

    /// <summary>
    ///     Bez filtra stanice sa aktuálna stanica riadi vybraným vlakom.
    /// </summary>
    private void FollowSelectedStation()
    {
        if (IsMultiStation && _stationFilter is null && SelectedRuns() is [var run, ..])
            SetCurrentStation(run.Station);
    }

    /// <summary>
    ///     Jazdy stanice - pri jednej stanici všetky jazdy plánu.
    /// </summary>
    /// <param name="station">Stanica.</param>
    /// <returns>Jazdy, alebo <see langword="null" />, ak nie je naplánované.</returns>
    private IReadOnlyList<TrainRun>? StationRuns(GvdData? station) =>
        _engine?.Runs is not { } runs ? null
        : IsMultiStation ? runs.Where(run => ReferenceEquals(run.Station, station)).ToList()
        : runs;
}
