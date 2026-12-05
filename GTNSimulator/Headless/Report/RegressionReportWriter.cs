using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using GTNSimulator.Properties;
using GTNSimulator.Tools;
using StationSimulator.Contracts.Recordings;

namespace GTNSimulator.Headless.Report;

/// <summary>
///     Zostavenie výsledku z porovnania záznamov a jeho výpis - text do konzoly a súboru, JSON do súboru <c>.json</c>.
/// </summary>
public static class RegressionReportWriter
{
    /// <summary>
    ///     Koľko rozdielov jednej tabule vypíše konzola - zvyšok je v porovnaní vo webe a v súbore výsledku.
    /// </summary>
    public const int ConsoleSteps = 20;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    ///     Tabule, ktoré sa v porovnaní líšia, s rozdielmi bez rovnakých krokov. Čas stavu sa prepočíta na virtuálny čas
    ///     simulácie podľa začiatku a zrýchlenia každého záznamu.
    /// </summary>
    /// <param name="comparison">Porovnanie zo StationSimulatora (základ je prvý záznam).</param>
    /// <param name="baseline">Virtuálny čas začiatku a zrýchlenie základu.</param>
    /// <param name="current">Virtuálny čas začiatku a zrýchlenie nového záznamu.</param>
    /// <returns>Tabule s rozdielmi.</returns>
    public static IReadOnlyList<BoardReport> Boards(RecordingComparisonDto comparison, (DateTime Start, double Speed) baseline,
        (DateTime Start, double Speed) current)
    {
        ArgumentNullException.ThrowIfNull(comparison);

        return comparison.Boards
            .Where(board => board.Result != BoardDifference.Same)
            .Select(board => new BoardReport(board.Id, board.Name, board.Result, board.Steps
                .Where(step => step.Kind != ComparisonStepKind.Same)
                .Select(step => new StepReport(step.Kind, State(step.A, baseline), State(step.B, current)))
                .ToList()))
            .ToList();
    }

    private static StateReport? State(BoardStateDto? state, (DateTime Start, double Speed) side) => state is null
        ? null
        : new StateReport(state.Time, side.Start + TimeSpan.FromSeconds(Math.Round(state.Time * side.Speed)), state.Rows);

    /// <summary>
    ///     Vypíše výsledok ako text.
    /// </summary>
    /// <param name="report">Výsledok.</param>
    /// <param name="writer">Kam.</param>
    /// <param name="maxSteps">Najviac rozdielov jednej tabule; <see langword="null" /> = všetky.</param>
    public static void WriteText(RegressionReport report, TextWriter writer, int? maxSteps)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(writer);

        switch (report.Result)
        {
            case RegressionResult.Failed:
                writer.WriteLine(Texts.F(Resources.Cli_Failed, report.Error));
                return;
            case RegressionResult.Recorded:
                writer.WriteLine(Texts.F(Resources.Cli_ReportRecorded, report.Recording));
                return;
            case RegressionResult.Same:
                writer.WriteLine(Texts.F(Resources.Cli_ReportSame, report.Baseline, report.BoardCount));
                break;
            default:
                writer.WriteLine(Texts.F(Resources.Cli_ReportDifferent, report.Baseline, report.Boards.Count, report.BoardCount));
                // pri zhode nie je co vysvetlovat
                if (PlanText(report.Plan) is { } plan)
                    writer.WriteLine(plan);
                break;
        }

        foreach (var board in report.Boards)
            WriteBoard(writer, board, maxSteps);

        if (report.CompareUrl is { } url)
        {
            writer.WriteLine();
            writer.WriteLine(Texts.F(Resources.Cli_ReportUrl, url));
        }
    }

    private static void WriteBoard(TextWriter writer, BoardReport board, int? maxSteps)
    {
        writer.WriteLine();
        writer.WriteLine(Texts.F(Resources.Cli_ReportBoard, board.Id, board.Name, board.Result switch
        {
            BoardDifference.OnlyA => Resources.Cli_BoardOnlyBaseline,
            BoardDifference.OnlyB => Resources.Cli_BoardOnlyCurrent,
            _ => Resources.Cli_BoardDifferent
        }));

        var shown = maxSteps is { } max ? board.Steps.Take(max).ToList() : board.Steps;
        foreach (var step in shown)
        {
            writer.WriteLine(Texts.F(Resources.Cli_ReportStep, StepTime(step), step.Kind switch
            {
                ComparisonStepKind.Removed => Resources.Cli_StepRemoved,
                ComparisonStepKind.Added => Resources.Cli_StepAdded,
                _ => Resources.Cli_StepChanged
            }));

            if (step.Before is { } before)
                writer.WriteLine(Texts.F(Resources.Cli_ReportBefore, Rows(before)));
            if (step.After is { } after)
                writer.WriteLine(Texts.F(Resources.Cli_ReportAfter, Rows(after)));
        }

        if (board.Steps.Count > shown.Count)
            writer.WriteLine(Texts.F(Resources.Cli_ReportMoreSteps, board.Steps.Count - shown.Count));
    }

    /// <summary>
    ///     Čas rozdielu - v základe, pri pridanom texte v novom zázname; ak sa časy líšia, oba.
    /// </summary>
    private static string StepTime(StepReport step)
    {
        var before = step.Before?.Time;
        var after = step.After?.Time;
        var first = (before ?? after)!.Value.ToString("HH:mm:ss", CultureInfo.CurrentCulture);

        return before is { } a && after is { } b && a != b
            ? $"{first} / {b.ToString("HH:mm:ss", CultureInfo.CurrentCulture)}"
            : first;
    }

    private static string Rows(StateReport state) => state.Rows.All(row => row.Length == 0)
        ? Resources.Cli_EmptyBoard
        : string.Join(" | ", state.Rows);

    /// <summary>
    ///     Vysvetlenie, odkiaľ môžu byť rozdiely.
    /// </summary>
    private static string? PlanText(PlanMatch plan) => plan switch
    {
        PlanMatch.Same => Resources.Cli_PlanSame,
        PlanMatch.PlanDiffers => Resources.Cli_PlanDiffers,
        PlanMatch.TimetableDiffers => Resources.Cli_TimetableDiffers,
        _ => null
    };

    /// <summary>
    ///     Zapíše výsledok do súboru - <c>.json</c> ako JSON, inak text s parametrami, upozorneniami a všetkými rozdielmi.
    /// </summary>
    /// <param name="report">Výsledok.</param>
    /// <param name="path">Súbor.</param>
    public static void Save(RegressionReport report, string path)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(path);

        if (string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
        {
            File.WriteAllText(path, JsonSerializer.Serialize(report, Json), new UTF8Encoding(false));
            return;
        }

        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        if (report.Parameters is { } parameters)
            writer.WriteLine(Describe(parameters));
        foreach (var warning in report.Warnings)
            writer.WriteLine(Texts.F(Resources.Cli_Warning, warning));
        writer.WriteLine();
        WriteText(report, writer, null);
    }

    /// <summary>
    ///     Parametre behu jedným riadkom.
    /// </summary>
    /// <param name="note">Parametre.</param>
    /// <returns>Popis pre obsluhu.</returns>
    public static string Describe(RunNote note)
    {
        ArgumentNullException.ThrowIfNull(note);

        var until = note.Until?.ToString("HH:mm:ss", CultureInfo.CurrentCulture) ?? Resources.Cli_UntilEnd;
        return Texts.F(Resources.Cli_Parameters, note.Day.ToString("d", CultureInfo.CurrentCulture),
            note.From.ToString("HH:mm:ss", CultureInfo.CurrentCulture), until, note.Seed, note.Speed, note.Warmup);
    }
}
