using GTNSimulator.Data;
using GTNSimulator.Simulation;

namespace GTNSimulator.DocScreenshots;

/// <summary>
///     Hlavné okno s viacerými stanicami servera INISS2 (<see cref="Iniss2Demo" />) - stanice okrem zastávky,
///     naplánovaný deň s meškaním preneseným do ďalších staníc a koľajový diagram stanice vybraného vlaku.
/// </summary>
internal sealed class MultiStationWindow : IDisposable
{
    public MultiStationWindow(string grafikonDir)
    {
        // naposledy vybrane stanice - okno sa na stanice nepyta
        Program.Session.Config.Stations.Set(grafikonDir, [Iniss2Demo.Lipovec, Iniss2Demo.Javorina, Iniss2Demo.Kamenica]);

        var type = typeof(SimulationEngine).Assembly.GetType("GTNSimulator.FMain", true)!;
        Form = (Form)Activator.CreateInstance(type, Program.Session)!;
        Form.Load -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), Form, "FMain_Load");
        Form.StartPosition = FormStartPosition.Manual;
        Form.Location = new Point(40, 40);
        Form.Size = new Size(1360, 780);
        Form.Show();
        Pump.Events();

        Invoke("LoadGvd", grafikonDir);
        Pump.Events();
    }

    public Form Form { get; }

    /// <summary>
    ///     Okno výberu staníc grafikonu bez predvoleného výberu.
    /// </summary>
    public static Form CreateChooseStation(string grafikonDir) =>
        MainWindow.CreateDialog("GTNSimulator.FChooseStation", Iniss2GvdReader.FindStations(grafikonDir)!, Array.Empty<Iniss2Station>());

    /// <summary>
    ///     Deň naplánovaný od 5:00, vlak 3303 odíde z Lipovca o 8 minút neskôr a meškanie sa prenesie do ďalších
    ///     staníc. Vybraný je vlak 3303 v Javorine, diagram ukazuje jej koľaje.
    /// </summary>
    public void PrepareDay(DateTime day)
    {
        ((ExControls.ExDateTimePicker)Field("dtpDay")!).Value = day;
        ((ExControls.ExDateTimePicker)Field("dtpFrom")!).Value = day.AddHours(5);
        Invoke("Plan", day, day.AddHours(5), null, null);

        var engine = (SimulationEngine)Field("_engine")!;
        var late = engine.Runs!.Single(run => run.Train.Number == "3303" && run.Station.StationId == Iniss2Demo.Lipovec);
        engine.Edit(late, (run, context) => PlanEditing.SetDepartureDelay(run, run.DepartureDelay + TimeSpan.FromMinutes(8), context));

        Invoke("SetTrackDiagramVisible", true);
        var diagram = (Control)Field("trackDiagram")!;
        diagram.GetType().GetProperty("HourWidth")!.SetValue(diagram, diagram.LogicalToDeviceUnits(150));
        Pump.Events();

        var grid = (DataGridView)Field("dgvPlan")!;
        var row = grid.Rows.Cast<DataGridViewRow>()
            .First(candidate => candidate.Tag is TrainRun { Train.Number: "3303" } run && run.Station.StationId == Iniss2Demo.Javorina);
        grid.ClearSelection();
        grid.CurrentCell = row.Cells[1];
        row.Selected = true;
        Pump.Events();
    }

    private object? Field(string name) => Form.GetType().GetField(name, Program.Any)!.GetValue(Form);

    private object? Invoke(string name, params object?[] args)
    {
        var method = Form.GetType().GetMethods(Program.Any).Single(m => m.Name == name && m.GetParameters().Length == args.Length);
        return method.Invoke(Form, args);
    }

    public void Dispose()
    {
        Form.Close();
        Form.Dispose();
    }
}
