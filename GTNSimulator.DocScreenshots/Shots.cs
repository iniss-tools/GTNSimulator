namespace GTNSimulator.DocScreenshots;

/// <summary>
///     Snímky okien GTNSimulatora pre jednu tému.
/// </summary>
internal sealed class Shots(Program.Options options, string theme, List<string> log)
{
    /// <summary>
    ///     Simulovaný deň - pondelok v platnosti ukážkového grafikonu.
    /// </summary>
    private static readonly DateTime Day = new(2027, 3, 15);

    private int _count;

    public int Run(string gvdDir, string iniss2Dir)
    {
        using var main = new MainWindow(gvdDir);

        Shot("hlavne-okno/hlavne-okno", main.Form, () => main.PrepareRunningDay(Day));
        if (options.Check)
        {
            main.CheckEditing(log);
            main.CheckDiagram(log, Day);
        }
        Shot("hlavne-okno/rucna-sprava", main.Form, () => main.ShowManualMessage(true));
        main.ShowManualMessage(false);
        Shot("plan/kolajovy-diagram", main.Form, () => main.ShowTrackDiagram(true, Day));
        main.ShowTrackDiagram(false, Day);

        // v nastaveniach ma byt predvolene spojenie, nie port falosneho INISSu
        Program.Session.Config.Connection.Port = 4000;
        foreach (var (slug, panel) in new[]
                 {
                     ("nastavenia-programu", "pGeneral"),
                     ("simulacia", "pSimulation"),
                     ("spojenie", "pConnection"),
                     ("stationsimulator", "pStationSimulator"),
                     ("agenti", "pMcp"),
                     ("vzhlad", "pAppearance"),
                     ("klavesove-skratky", "pShortcuts"),
                     ("styly", "pStyles"),
                     ("pisma", "pFonts"),
                 })
            Dialog($"nastavenia-programu/{slug}", () => main.CreateSettings(panel));
        Dialog("plan/pridat-meskanie", () => MainWindow.CreateDialog("GTNSimulator.FAddDelay", 2, Day.AddHours(9).AddMinutes(15)));
        Dialog("plan/kolaje", main.CreateTracks);
        Dialog("plan/vyluka-kolaje", () => main.CreateTrackClosure(Day));

        // viac stanic servera INISS2
        Dialog("prve-kroky/vyber-stanic", () => MultiStationWindow.CreateChooseStation(iniss2Dir));
        const string multi = "prve-kroky/viac-stanic";
        if (options.Only is null || multi.Contains(options.Only, StringComparison.Ordinal))
        {
            using var window = new MultiStationWindow(iniss2Dir);
            Shot(multi, window.Form, () => window.PrepareDay(Iniss2Demo.Day));
        }

        return _count;
    }

    private void Dialog(string name, Func<Form> create)
    {
        if (options.Only is { } only && !name.Contains(only, StringComparison.Ordinal))
            return;

        using var form = create();
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(80, 80);
        form.Show();
        Pump.Events(40);
        form.Refresh();
        Pump.Events(20);

        Shot(name, form, () => { });
        form.Close();
    }

    private void Shot(string name, Form form, Action prepare)
    {
        if (options.Only is { } only && !name.Contains(only, StringComparison.Ordinal))
            return;

        prepare();
        Pump.Events();

        var file = Path.Combine(options.OutDir, $"{name}-{theme}.png");
        WindowCapture.Save(form, file);
        log.Add("snímka: " + file);
        _count++;
    }
}
