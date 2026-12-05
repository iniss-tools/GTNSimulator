using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using GTNSimulator.Properties;
using GTNSimulator.Tools;
using StationSimulator.Contracts.Display;
using StationSimulator.Contracts.Recordings;

namespace GTNSimulator.Headless.Report;

/// <summary>
///     Zostavenie výsledku z porovnania záznamov a jeho výpis - text do konzoly a súboru, JSON do súboru <c>.json</c>.
/// </summary>
public static class RegressionReportWriter
{
    /// <summary>
    ///     Koľko rozdielov jednej tabule alebo postupnosti hlásení vypíše konzola - zvyšok je v porovnaní vo webe
    ///     a v súbore výsledku.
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
        : new StateReport(state.Time, VirtualTime(state.Time, side), state.Rows);

    /// <summary>
    ///     Kanály ústrední a fronty rozhlasu, ktorých hlásenia sa v porovnaní líšia, s rozdielmi bez rovnakých hlásení.
    ///     Začiatok hlásenia sa prepočíta na virtuálny čas simulácie ako pri tabuliach.
    /// </summary>
    /// <param name="comparison">Porovnanie zo StationSimulatora (základ je prvý záznam).</param>
    /// <param name="baseline">Virtuálny čas začiatku a zrýchlenie základu.</param>
    /// <param name="current">Virtuálny čas začiatku a zrýchlenie nového záznamu.</param>
    /// <returns>Postupnosti hlásení s rozdielmi.</returns>
    public static IReadOnlyList<AnnouncementReport> Announcements(RecordingComparisonDto comparison, (DateTime Start, double Speed) baseline,
        (DateTime Start, double Speed) current)
    {
        ArgumentNullException.ThrowIfNull(comparison);

        return comparison.Announcements
            .Where(sequence => sequence.Result != BoardDifference.Same)
            .Select(sequence => new AnnouncementReport(sequence.Id, sequence.Name, sequence.Channel, sequence.Queue, sequence.Result,
                sequence.Steps
                    .Where(step => step.Kind != ComparisonStepKind.Same)
                    .Select(step => new AnnouncementStepReport(step.Kind, Announcement(step.A, baseline), Announcement(step.B, current)))
                    .ToList()))
            .ToList();
    }

    private static AnnouncementStateReport? Announcement(RecordedAnnouncementDto? announcement, (DateTime Start, double Speed) side) =>
        announcement is null
            ? null
            : new AnnouncementStateReport(announcement.Start, VirtualTime(announcement.Start, side), announcement.Result, announcement.Sounds)
            {
                Pauses = announcement.Pauses,
                Title = announcement.Title,
                Circuit = announcement.Circuit,
                Value = announcement.Value
            };

    /// <summary>
    ///     Čas od začiatku záznamu [s] ako virtuálny čas simulácie.
    /// </summary>
    private static DateTime VirtualTime(double offset, (DateTime Start, double Speed) side) =>
        side.Start + TimeSpan.FromSeconds(Math.Round(offset * side.Speed));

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
                // bez kanalov a front (starsi StationSimulator, ziadna ustredna) ako pred porovnanim hlaseni
                writer.WriteLine(report.AnnouncementCount == 0
                    ? Texts.F(Resources.Cli_ReportSame, report.Baseline, report.BoardCount)
                    : Texts.F(Resources.Cli_ReportSameAnnouncements, report.Baseline, report.BoardCount, report.AnnouncementCount));
                break;
            default:
                writer.WriteLine(report.AnnouncementCount == 0
                    ? Texts.F(Resources.Cli_ReportDifferent, report.Baseline, report.Boards.Count, report.BoardCount)
                    : Texts.F(Resources.Cli_ReportDifferentAnnouncements, report.Baseline, report.Boards.Count, report.BoardCount,
                        report.Announcements.Count, report.AnnouncementCount));
                // pri zhode nie je co vysvetlovat
                if (PlanText(report.Plan) is { } plan)
                    writer.WriteLine(plan);
                break;
        }

        foreach (var board in report.Boards)
            WriteBoard(writer, board, maxSteps);
        foreach (var sequence in report.Announcements)
            WriteAnnouncements(writer, sequence, maxSteps);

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
            writer.WriteLine(Texts.F(Resources.Cli_ReportStep, StepTime(step.Before?.Time, step.After?.Time), step.Kind switch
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

    private static void WriteAnnouncements(TextWriter writer, AnnouncementReport sequence, int? maxSteps)
    {
        writer.WriteLine();
        // zariadenie bez nazvu pomenuje ako web StationSimulatora
        var name = sequence.Name.Length > 0
            ? sequence.Name
            : sequence.Queue is null ? Resources.Cli_AnnouncementExchangeDevice : Resources.Cli_AnnouncementRemoteDevice;
        var device = $"{sequence.Id} {name}";
        writer.WriteLine(Texts.F(Resources.Cli_ReportAnnouncements, device, StreamLabel(sequence), sequence.Result switch
        {
            BoardDifference.OnlyA => Resources.Cli_AnnouncementsOnlyBaseline,
            BoardDifference.OnlyB => Resources.Cli_AnnouncementsOnlyCurrent,
            _ => Resources.Cli_BoardDifferent
        }));

        var shown = maxSteps is { } max ? sequence.Steps.Take(max).ToList() : sequence.Steps;
        foreach (var step in shown)
        {
            writer.WriteLine(Texts.F(Resources.Cli_ReportStep, StepTime(step.Before?.Time, step.After?.Time), step.Kind switch
            {
                ComparisonStepKind.Removed => Resources.Cli_StepRemoved,
                ComparisonStepKind.Added => Resources.Cli_StepAdded,
                _ => Resources.Cli_StepAnnouncementChanged
            }));

            if (step.Before is { } before)
                writer.WriteLine(Texts.F(Resources.Cli_ReportBefore, AnnouncementText(before)));
            if (step.After is { } after)
                writer.WriteLine(Texts.F(Resources.Cli_ReportAfter, AnnouncementText(after)));
        }

        if (sequence.Steps.Count > shown.Count)
            writer.WriteLine(Texts.F(Resources.Cli_ReportMoreSteps, sequence.Steps.Count - shown.Count));
    }

    /// <summary>
    ///     Kanál ústredne alebo fronta vzdialeného INISSu, z ktorej postupnosť je.
    /// </summary>
    private static string StreamLabel(AnnouncementReport sequence) => sequence.Queue switch
    {
        "" => Resources.Cli_AnnouncementSingleQueue,
        { } queue => Texts.F(Resources.Cli_AnnouncementQueue, queue),
        null when sequence.Channel > 0 => Texts.F(Resources.Cli_AnnouncementChannel, sequence.Channel),
        _ => Resources.Cli_AnnouncementAudio
    };

    /// <summary>
    ///     Hlásenie jedným riadkom - titulok, nahrávky s nenulovými pauzami, hodnota a okruh, teda to, čo sa porovnáva.
    /// </summary>
    private static string AnnouncementText(AnnouncementStateReport announcement)
    {
        var parts = new List<string>();
        if (announcement.Title is { } title)
            parts.Add(Texts.F(Resources.Cli_AnnouncementTitle, title));
        if (announcement.Sounds.Count > 0)
            parts.Add(string.Join(", ", announcement.Sounds.Select((sound, i) => Sound(sound, announcement.Pauses, i))));
        if (announcement.Value is { } value)
            parts.Add(Texts.F(Resources.Cli_AnnouncementValue, value));
        if (announcement.Circuit is { } circuit)
            parts.Add(Texts.F(Resources.Cli_AnnouncementCircuit, circuit));

        return parts.Count == 0 ? Resources.Cli_AnnouncementEmpty : string.Join(" | ", parts);
    }

    private static string Sound(string sound, IReadOnlyList<SoundPauseDto>? pauses, int index) =>
        pauses is { } list && index < list.Count && list[index] is { } pause && (pause.BeforeMs != 0 || pause.AfterMs != 0)
            ? Texts.F(Resources.Cli_AnnouncementPause, sound, pause.BeforeMs, pause.AfterMs)
            : sound;

    /// <summary>
    ///     Čas rozdielu - v základe, pri pridanom texte alebo hlásení v novom zázname; ak sa časy líšia, oba.
    /// </summary>
    private static string StepTime(DateTime? before, DateTime? after)
    {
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
