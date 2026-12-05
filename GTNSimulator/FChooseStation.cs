using ExControls;
using GTNSimulator.Data;
using GTNSimulator.Properties;
using GTNSimulator.Tools;
using ToolsCore.Tools;

namespace GTNSimulator;

/// <summary>
///     Výber staníc INISS2, ktoré sa majú simulovať naraz. Stanice sú z jedného grafikonu, pri viacerých grafikonoch
///     sa najprv vyberie grafikon.
/// </summary>
internal sealed partial class FChooseStation : ExForm
{
    private readonly IReadOnlyList<Iniss2Station> _stations;
    // zaskrtnute stanice kazdeho grafikonu - pri prepinani grafikonov sa vyber nestrati
    private readonly Dictionary<string, HashSet<Iniss2Station>> _checked = new(StringComparer.OrdinalIgnoreCase);
    private bool _filling;

    /// <summary>
    ///     Vytvorí dialóg nad stanicami.
    /// </summary>
    /// <param name="stations">Stanice na výber v poradí zoznamu grafikonov.</param>
    /// <param name="preselected">Predvolene zaškrtnuté stanice. Grafikon bez nich má zaškrtnuté všetky stanice okrem
    ///     zastávok.</param>
    public FChooseStation(IReadOnlyList<Iniss2Station> stations, IEnumerable<Iniss2Station> preselected)
    {
        ArgumentNullException.ThrowIfNull(stations);
        ArgumentNullException.ThrowIfNull(preselected);

        InitializeComponent();
        this.ApplyThemeAndFonts();

        _stations = stations;
        var chosen = preselected.ToHashSet();
        var groups = stations.Select(station => station.Group).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        foreach (var group in groups)
        {
            var inGroup = InGroup(group).ToList();
            var selected = inGroup.Where(chosen.Contains).ToHashSet();
            _checked[group] = selected.Count > 0 ? selected : inGroup.Where(station => !station.IsStop).ToHashSet();
        }

        cbGroup.Items.AddRange(groups.Cast<object>().ToArray());
        flowGroup.Visible = groups.Count > 1;

        if (groups.Count == 0)
        {
            UpdateCount();
            return;
        }

        var first = stations.FirstOrDefault(chosen.Contains)?.Group;
        cbGroup.SelectedIndex = Math.Max(0, groups.FindIndex(group => string.Equals(group, first, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    ///     Zaškrtnuté stanice vybraného grafikonu v poradí zoznamu grafikonov.
    /// </summary>
    public IReadOnlyList<Iniss2Station> Selected => SelectedGroup is { } group
        ? InGroup(group).Where(_checked[group].Contains).ToList()
        : [];

    private string? SelectedGroup => cbGroup.SelectedItem as string;

    private IEnumerable<Iniss2Station> InGroup(string group) =>
        _stations.Where(station => string.Equals(station.Group, group, StringComparison.OrdinalIgnoreCase));

    private void cbGroup_SelectedIndexChanged(object? sender, EventArgs e) => FillStations();

    private void FillStations()
    {
        _filling = true;
        clbStations.BeginUpdate();
        try
        {
            clbStations.Items.Clear();
            if (SelectedGroup is not { } group)
                return;

            foreach (var station in InGroup(group))
                clbStations.Items.Add(new Item(station), _checked[group].Contains(station));
        }
        finally
        {
            clbStations.EndUpdate();
            _filling = false;
        }

        UpdateCount();
    }

    private void bAll_Click(object? sender, EventArgs e) => SetChecked(station => !station.IsStop);

    private void bNone_Click(object? sender, EventArgs e) => SetChecked(_ => false);

    private void SetChecked(Func<Iniss2Station, bool> check)
    {
        for (var i = 0; i < clbStations.Items.Count; i++)
            if (clbStations.Items[i] is Item item)
                clbStations.SetItemChecked(i, check(item.Station));
    }

    private void clbStations_ItemCheck(object? sender, ItemCheckEventArgs e)
    {
        if (_filling || SelectedGroup is not { } group || clbStations.Items[e.Index] is not Item item)
            return;

        if (e.NewValue == CheckState.Checked)
            _checked[group].Add(item.Station);
        else
            _checked[group].Remove(item.Station);

        UpdateCount();
    }

    private void UpdateCount()
    {
        var count = SelectedGroup is { } group ? _checked[group].Count : 0;
        lCount.Text = Texts.F(Resources.Choose_Count, count, clbStations.Items.Count);
        bOk.Enabled = count > 0;
    }

    private sealed class Item(Iniss2Station station)
    {
        public Iniss2Station Station { get; } = station;

        public override string ToString() =>
            Texts.F(Station.IsStop ? Resources.Choose_StopItem : Resources.Choose_StationItem, Station.Name, Station.Number);
    }
}
