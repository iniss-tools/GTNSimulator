using GVDEditor.Domain.Entities;
using GTNSimulator.Data;
using GTNSimulator.Gtn;
using GTNSimulator.Properties;
using GTNSimulator.Simulation;
using GTNSimulator.Tools;
using Serilog;
using ToolsCore.Tools;

namespace GTNSimulator;

internal sealed partial class FMain
{
    private GvdStations? _stations;
    // stanica diagramu, kolaji, vyluky a rucnej spravy - pri viacerych staniciach podla filtra alebo vybraneho vlaku
    private GvdData? _station;
    private string? _gvdDir;
    private IReadOnlyList<DelayReason> _delayReasons = [];
    // chyby vyberu stanic pri starte - ukazu sa s chybami prikazoveho riadka, inak idu do zaznamu
    private List<string>? _startupErrors;

    /// <summary>
    ///     Simuluje sa viac staníc servera INISS2 naraz.
    /// </summary>
    private bool IsMultiStation => _stations is { IsMultiple: true };

    private async void ChooseGvd()
    {
        if (_gvdDir is not null && Directory.Exists(_gvdDir))
            fbdGvd.SelectedPath = _gvdDir;

        fbdGvd.Description = Resources.Main_ChooseGvdDir;
        fbdGvd.UseDescriptionForTitle = true;

        if (await fbdGvd.ShowDialogAsync(this) == DialogResult.OK && !IsDisposed)
            LoadStations(fbdGvd.SelectedPath, true);
    }

    /// <summary>
    ///     Zmena staníc otvoreného grafikonu INISS2 - dialóg ponúkne stanice celého grafikonu.
    /// </summary>
    private void ChooseStations()
    {
        if (_gvdDir is null || _stations is not { IsIniss2: true })
            return;

        LoadStations(GrafikonDir(_gvdDir), true);
    }

    /// <summary>
    ///     Priečinok grafikonu INISS2 - pri priečinku stanice jeho nadradený, inak priečinok bez zmeny.
    /// </summary>
    private static string GrafikonDir(string dir) =>
        Iniss2GvdReader.IsStationDir(dir) ? Path.GetDirectoryName(Path.GetFullPath(dir))! : dir;

    /// <summary>
    ///     Načíta grafikon bez otázok - grafikon INISS2 s naposledy vybranými stanicami.
    /// </summary>
    /// <param name="dir">Priečinok s grafikonom (<c>DATA\stanica.rok</c>), stanica alebo grafikon INISS2.</param>
    private void LoadGvd(string dir) => LoadStations(dir, false);

    /// <summary>
    ///     Načíta grafikon. Doterajší plán sa zahodí - patril k inému grafikonu.
    /// </summary>
    /// <param name="dir">Priečinok s grafikonom (<c>DATA\stanica.rok</c>), stanica, grafikon, dáta alebo inštalácia INISS2.</param>
    /// <param name="ask">Pri viacerých staniciach INISS2 sa vždy spýta, ktoré simulovať. Inak použije naposledy vybrané
    ///     stanice grafikonu, ak nejaké sú.</param>
    /// <param name="selector">Stanice grafikonu INISS2 bez otázky a bez zapamätania - z príkazového riadka alebo zo scenára.</param>
    /// <param name="confirm">Spýtať sa, či zahodiť ručné zmeny plánu.</param>
    /// <returns><see langword="true" />, ak sa grafikon načítal.</returns>
    private bool LoadStations(string dir, bool ask, StationSelector? selector = null, bool confirm = true) =>
        LoadStations(dir, ask, selector, confirm, out _);

    /// <inheritdoc cref="LoadStations(string, bool, StationSelector?, bool)" />
    /// <param name="error">Chyba načítania; <see langword="null" />, ak sa grafikon načítal alebo používateľ výber zrušil.</param>
    private bool LoadStations(string dir, bool ask, StationSelector? selector, bool confirm, out string? error)
    {
        error = null;
        if (confirm && !ConfirmDiscardChanges())
            return false;

        GvdStations stations;
        string project;
        try
        {
            if (ResolveStations(dir, ask, selector) is not { } resolved)
                return false;

            project = resolved.Project;
            stations = Iniss2GvdReader.IsStationDir(resolved.Dirs[0])
                ? Iniss2GvdReader.ReadMany(resolved.Dirs)
                : new GvdStations(GvdLightReader.Read(resolved.Dirs[0]));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException
                                      or ArgumentException or KeyNotFoundException)
        {
            Log.Error(e, "Grafikon {Directory} sa nepodarilo nacitat", dir);
            AppendLog(LogKind.Error, Texts.F(Resources.Log_GvdLoadFailed, e.Message));
            error = e.Message;
            return false;
        }

        DisposeEngine();

        _stations = stations;
        _station = stations.First;
        _gvdDir = project;
        LoadDelayReasons(stations.First, project);

        AppRegistry.SetUsageOfProject(project);
        AppRegistry.SetLastProject(project);
        SetRecentGvd();

        InitStations();
        FillGrid();
        FillManualFromGvd();
        RestartGtnLog();
        UpdateTitle();
        UpdateStatus();
        UpdateCommandStates();

        if (stations.IsMultiple)
        {
            Log.Information("Grafikon {Directory} nacitany: {Stations} stanic, {Trains} vlakov", project, stations.Count,
                stations.Sum(station => station.Trains.Count));
            AppendLog(LogKind.Info, Texts.F(Resources.Log_StationsLoaded, project, StationsText(stations.Count)));
            foreach (var station in stations)
                AppendLog(LogKind.Info, Texts.F(Resources.Log_StationLoaded, StationName(station), StationField(station),
                    station.Trains.Count, UsableTracks(station).Count));
        }
        else
        {
            Log.Information("Grafikon {Directory} nacitany: {Trains} vlakov", project, stations.First.Trains.Count);
            AppendLog(LogKind.Info, Texts.F(Resources.Log_GvdLoaded, project, stations.First.Trains.Count, UsableTracks(stations.First).Count));
        }

        if (stations.Iniss2 is { } iniss2)
            AppendLog(LogKind.Info, iniss2.GtnPort is { } port ? Texts.F(Resources.Log_Iniss2Gvd, port) : Resources.Log_Iniss2GtnOff);

        return true;
    }

    /// <summary>
    ///     Z priečinka inštalácie, servera, dát alebo grafikonu INISS2 určí stanice. Pri viacerých sa spýta, ak treba.
    ///     Iný priečinok ostáva bez zmeny.
    /// </summary>
    /// <param name="dir">Otváraný priečinok.</param>
    /// <param name="ask">Spýtať sa aj vtedy, keď sú v grafikone naposledy vybrané stanice.</param>
    /// <param name="selector">Stanice bez otázky - pri priečinku stanice sa vyberajú z jej grafikonu.</param>
    /// <returns>Priečinky staníc na načítanie a priečinok, ktorý si program zapamätá (stanica alebo grafikon),
    ///     alebo <see langword="null" />, ak používateľ výber zrušil.</returns>
    private (IReadOnlyList<string> Dirs, string Project)? ResolveStations(string dir, bool ask, StationSelector? selector)
    {
        if (selector is not null)
            dir = GrafikonDir(dir);

        if (Iniss2GvdReader.IsStationDir(dir) || Iniss2GvdReader.FindStations(dir) is not { } stations)
            return ([dir], dir);

        if (stations.Count == 0)
            throw new FormatException(Texts.F(Resources.Error_Iniss2NoStation, dir));

        if (selector is not null && SelectStations(stations, selector, dir) is { Count: > 0 } picked)
            return Selection(picked);

        if (stations.Count == 1)
            return Selection(stations);

        var remembered = RememberedStations(stations);
        if (!ask && IsOneGrafikon(stations) && remembered.Count > 0)
            return Selection(remembered);

        // pri zmene vyberu su predvolene stanice, ktore sa prave simuluju
        var loaded = stations.Where(IsLoaded).ToList();
        using var dialog = new FChooseStation(stations, loaded.Count > 0 ? loaded : remembered);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Selected is not { Count: > 0 } selected)
            return null;

        Config.Stations.Set(GrafikonOf(selected[0]), selected.Select(station => station.Number));
        SaveConfig();

        return Selection(selected);

        static (IReadOnlyList<string>, string) Selection(IReadOnlyList<Iniss2Station> selected) =>
            (selected.Select(station => station.Directory).ToList(), selected.Count == 1 ? selected[0].Directory : GrafikonOf(selected[0]));
    }

    /// <summary>
    ///     Stanice, ktoré sa naposledy simulovali - výber sa pamätá pre každý grafikon.
    /// </summary>
    private List<Iniss2Station> RememberedStations(IReadOnlyList<Iniss2Station> stations) =>
        stations.Where(station => Config.Stations.Get(GrafikonOf(station)).Contains(station.Number)).ToList();

    /// <summary>
    ///     Stanice patria jednému grafikonu.
    /// </summary>
    private static bool IsOneGrafikon(IReadOnlyList<Iniss2Station> stations) =>
        stations.Select(GrafikonOf).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1;

    private static string GrafikonOf(Iniss2Station station) => Path.GetDirectoryName(Path.GetFullPath(station.Directory))!;

    /// <summary>
    ///     Stanice podľa výberu z príkazového riadka alebo scenára. Nenájdené stanice ohlási.
    /// </summary>
    /// <returns>Vybrané stanice, prázdny zoznam, ak sa nevybrala žiadna.</returns>
    private IReadOnlyList<Iniss2Station> SelectStations(IReadOnlyList<Iniss2Station> stations, StationSelector selector, string dir)
    {
        var grafikons = stations.GroupBy(station => station.Group, StringComparer.OrdinalIgnoreCase).ToList();
        if (grafikons.Count > 1)
        {
            ReportStationProblem(Texts.F(Resources.Args_StationGrafikons, dir));
            return [];
        }

        var missing = new List<string>();
        var picked = selector.Select(stations, missing);
        foreach (var token in missing)
            ReportStationProblem(Texts.F(Resources.Args_StationMissing, token, grafikons[0].Key));

        return picked;
    }

    /// <summary>
    ///     Problém s výberom staníc - pri štarte medzi chyby príkazového riadka, inak do záznamu.
    /// </summary>
    private void ReportStationProblem(string text)
    {
        if (_startupErrors is not null)
            _startupErrors.Add(text);
        else
            AppendLog(LogKind.Warning, text);
    }

    /// <summary>
    ///     Stanica sa práve simuluje.
    /// </summary>
    private bool IsLoaded(Iniss2Station station) => _stations is { IsIniss2: true } stations && stations.Any(loaded =>
        loaded.StationId == station.Number && string.Equals(loaded.Iniss2!.Group, station.Group, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    ///     Nový plán alebo grafikon zahodí ručné zmeny - spýta sa, ak nejaké sú.
    /// </summary>
    /// <returns><see langword="true" />, ak sa môže pokračovať.</returns>
    private bool ConfirmDiscardChanges()
    {
        if (_engine?.Runs is not { } runs || !runs.Any(run => run.IsChanged))
            return true;

        return Utils.ShowQuestion(Resources.Main_DiscardChanges, MessageBoxButtons.YesNo) == DialogResult.Yes;
    }

    private void SetRecentGvd()
    {
        tsmimRecentGvd.DropDownItems.Clear();
        tssbOpenGvd.DropDownItems.Clear();

        foreach (var project in AppRegistry.GetOpenedProjects())
        {
            var path = project.Path;
            foreach (var items in new[] { tsmimRecentGvd.DropDownItems, tssbOpenGvd.DropDownItems })
            {
                var item = new ToolStripMenuItem(path);
                item.Click += (_, _) =>
                {
                    if (Directory.Exists(path))
                        LoadGvd(path);
                    else
                        AppendLog(LogKind.Error, Texts.F(Resources.Log_GvdMissing, path));
                };
                item.ApplyThemeAndFont();
                items.Add(item);
            }
        }

        tsmimRecentGvd.Enabled = tsmimRecentGvd.DropDownItems.Count > 0;
    }

    /// <summary>
    ///     Koľaje stanice, na ktoré sa dá postaviť vlak.
    /// </summary>
    private static List<Track> UsableTracks(GvdData? station) => station?.Tracks.Where(TrackAllocator.CanUse).ToList() ?? [];

    /// <summary>
    ///     Koľaje stanice vylúčené z plánovania (nastavenia programu).
    /// </summary>
    private ISet<string> ExcludedTracks(GvdData station) => Config.ExcludedTracks.Get(station.StationId);

    private List<DelayReason> UsableReasons() => _delayReasons.Where(reason => reason.Usable).ToList();

    private void LoadDelayReasons(GvdData gvd, string gvdDir)
    {
        // server INISS2 spravu s dovodom meskania neprijima
        if (gvd.IsIniss2)
        {
            _delayReasons = [];
            return;
        }

        try
        {
            _delayReasons = DelayReasonReader.ReadForGvd(gvdDir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException)
        {
            _delayReasons = [];
            AppendLog(LogKind.Warning, Texts.F(Resources.Log_ReasonsFailed, e.Message));
            return;
        }

        if (_delayReasons.Count == 0)
        {
            AppendLog(LogKind.Warning, Texts.F(Resources.Log_ReasonsMissing, DelayReasonReader.SoundGroup));
            return;
        }

        foreach (var reason in _delayReasons)
            AppendLog(LogKind.Info, reason.Usable
                ? Texts.F(Resources.Log_Reason, reason.Number.ToString("00", CultureInfo.CurrentCulture), reason.Key, reason.Text)
                : Texts.F(Resources.Log_ReasonUnusable, reason.Number.ToString("00", CultureInfo.CurrentCulture), reason.Key));
    }

    /// <summary>
    ///     Text dôvodu meškania do tabuľky a zoznamov.
    /// </summary>
    /// <param name="number">Poradové číslo dôvodu, nula = bez dôvodu.</param>
    /// <returns>Text, pri nule prázdny.</returns>
    private string ReasonText(int number)
    {
        if (number == 0)
            return "";

        var reason = _delayReasons.FirstOrDefault(candidate => candidate.Number == number);

        return reason is null
            ? number.ToString("00", CultureInfo.CurrentCulture)
            : $"{reason.Number:00} - {reason.Text}";
    }

    /// <summary>
    ///     Koľaje, na ktoré smie simulátor stavať vlaky - pri viacerých staniciach koľaje aktuálnej stanice.
    /// </summary>
    private void ShowTracks()
    {
        if (_station is not { } station)
            return;

        using var dialog = new FTracks(station.Tracks, ExcludedTracks(station));
        if (IsMultiStation)
            dialog.Text = Texts.F(Resources.Main_DialogAtStation, dialog.Text, StationName(station));
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var excluded = dialog.ExcludedKeys;
        Config.ExcludedTracks.Set(station.StationId, excluded);
        SaveConfig();
        trackDiagram.SetExcluded(excluded.ToList());

        UpdateStatus();
        AppendStationLog(LogKind.Info, station, excluded.Count == 0
            ? Resources.Log_NoExcludedTracks
            : Texts.F(Resources.Log_ExcludedTracks, string.Join(", ", excluded.OrderBy(key => key))));
    }

    /// <summary>
    ///     Pole stanice do správ.
    /// </summary>
    private static string StationField(GvdData? station) => station is null ? "" : StationCodec.Encode(station.StationId);

    /// <summary>
    ///     Názov stanice do tabuľky a záznamu (pri INISS2 priečinok stanice).
    /// </summary>
    private static string StationName(GvdData station) => station.Info.ThisStation.Name;

    /// <summary>
    ///     Počet staníc v správnom tvare.
    /// </summary>
    private static string StationsText(int count) =>
        Texts.Count(count, Resources.Main_StationsOne, Resources.Main_StationsFew, Resources.Main_StationsMany);

    /// <summary>
    ///     Vlak do záznamu - pri viacerých staniciach aj so stanicou, číslo vlaku samo nestačí.
    /// </summary>
    private string RunName(TrainRun run) =>
        IsMultiStation ? Texts.F(Resources.Main_RunAtStation, run.Train.Number, StationName(run.Station)) : run.Train.Number;

    /// <summary>
    ///     Záznam o stanici - pri viacerých staniciach s jej názvom.
    /// </summary>
    private void AppendStationLog(LogKind kind, GvdData station, string text) =>
        AppendLog(kind, IsMultiStation ? Texts.F(Resources.Log_AtStation, StationName(station), text) : text);
}
