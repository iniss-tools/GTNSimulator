using ToolsCore.Iniss.Tools;
using ToolsCore.Iniss2;

namespace GTNSimulator.DocScreenshots;

/// <summary>
///     Fiktívny server INISS2 pre snímky viacerých staníc - trať Lipovec, Horany (zastávka), Javorina a Kamenica
///     s osobnými vlakmi a rýchlikmi. Čísla staníc 99xxxxx sú mimo skutočných.
/// </summary>
internal static class Iniss2Demo
{
    public const int Lipovec = 9900010;
    public const int Horany = 9900015;
    public const int Javorina = 9900020;
    public const int Kamenica = 9900030;

    /// <summary>
    ///     Simulovaný deň - pondelok v platnosti grafikonu 2030.
    /// </summary>
    public static readonly DateTime Day = new(2030, 3, 18);

    private static readonly (int Number, string Name, int Tracks, string? Flags)[] Stations =
    [
        (Lipovec, "01 Lipovec", 3, null),
        (Horany, "02 Horany", 1, "ZASTAVKA"),
        (Javorina, "03 Javorina", 4, null),
        (Kamenica, "04 Kamenica", 2, null)
    ];

    // trasy vlakov: druh, cislo a zastavenia (stanica, prichod, odchod v minutach od polnoci)
    private static readonly (string Kind, string Number, (int Station, int? Arrival, int? Departure)[] Stops)[] Trains =
    [
        ("Os", "3301", [(Lipovec, null, 330), (Horany, 345, 346), (Javorina, 358, 360), (Kamenica, 380, null)]),
        ("Os", "3302", [(Kamenica, null, 360), (Javorina, 380, 382), (Horany, 394, 395), (Lipovec, 410, null)]),
        ("R", "611", [(Lipovec, null, 400), (Javorina, 420, 422), (Kamenica, 440, null)]),
        ("Os", "3401", [(Javorina, null, 420), (Kamenica, 440, null)]),
        ("Os", "3303", [(Lipovec, null, 450), (Horany, 465, 466), (Javorina, 478, 480), (Kamenica, 500, null)]),
        ("Os", "3304", [(Kamenica, null, 480), (Javorina, 500, 502), (Horany, 514, 515), (Lipovec, 530, null)]),
        ("R", "612", [(Kamenica, null, 540), (Javorina, 560, 562), (Lipovec, 600, null)]),
        ("Os", "3305", [(Lipovec, null, 570), (Horany, 585, 586), (Javorina, 598, 600), (Kamenica, 620, null)])
    ];

    /// <summary>
    ///     Zostaví server do <paramref name="root" /> (existujúci obsah zmaže) a vráti priečinok grafikonu.
    /// </summary>
    public static string Build(string root, List<string> log)
    {
        // zmazat sa smie len priecinok, ktory vytvoril harness (so znackou), nikdy skutocny server
        var marker = Path.Combine(root, ".docshots");
        if (Directory.Exists(root))
        {
            if (!File.Exists(marker))
                throw new InvalidOperationException($"Priečinok {root} existuje a nevytvoril ho harness – nezmaže sa. Zadaj iný cez --work.");
            Directory.Delete(root, true);
        }

        Directory.CreateDirectory(root);
        File.WriteAllText(marker, "Ukážkový server INISS2 pre GTNSimulator.DocScreenshots – pri ďalšom spustení sa zmaže.");

        var installation = new Iniss2Installation(Path.Combine(root, Iniss2Installation.ServerDirName));
        var dataDir = installation.DataDir;
        void Write(string relative, string text)
        {
            var file = Path.Combine(dataDir, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text, Encodings.Win1250);
        }

        Write("Config.xml", """<INISSCFG GTNPort="1090" />""");
        Write("DirList.xml", "<DL><g n=\"2030\">"
                             + string.Concat(Stations.Select(station => $"<i s=\"{station.Number}\" d=\"{station.Name}\""
                                                                        + (station.Flags is null ? "" : $" f=\"{station.Flags}\"") + " />"))
                             + "</g></DL>");

        foreach (var (number, name, tracks, _) in Stations)
        {
            Write(Path.Combine("2030", name, "SR70.TXT"), number.ToString(CultureInfo.InvariantCulture) + "\r\n");
            Write(Path.Combine("2030", name, "PositionsDef.xml"), "<POZICE>"
                + string.Concat(Enumerable.Range(1, tracks).Select(track =>
                    $"<pos k=\"{track}\" n=\"{track}\" tabkolej=\"{track}\" zvukkolej=\"{track:00}00\" />"))
                + "</POZICE>");
            Write(Path.Combine("2030", name, "Positions.xml"), "<POZICESPOJU />");
        }

        Write(Path.Combine("2030", "GV.XML"), "<GV f=\"1\" l=\"C\">"
            + string.Concat(Stations.Select(station => $"<s>{station.Number}</s>"))
            + string.Concat(Trains.Select(train => "<v o=\"2029-12-15\" d=\"2030-12-14\"><v>"
                + string.Concat(train.Stops.Select((stop, index) => $"<z c=\"{stop.Station}\""
                    + (stop.Arrival is { } arrival ? $" p=\"{arrival}\"" : "")
                    + (stop.Departure is { } departure ? $" o=\"{departure}\"" : "")
                    + " f=\"Z\""
                    + (index == 0 ? $" dcv=\"{train.Number}\" dv=\"{train.Kind}\"" : "")
                    + " />"))
                + "</v></v>"))
            + "</GV>");

        // dnesny log servera - bez neho stavovy riadok upozorni, ze log este neexistuje
        var gtnLog = installation.GtnLogFile(DateOnly.FromDateTime(DateTime.Today));
        Directory.CreateDirectory(Path.GetDirectoryName(gtnLog)!);
        File.WriteAllText(gtnLog, "");

        var grafikonDir = Path.Combine(dataDir, "2030");
        log.Add("server INISS2: " + grafikonDir);
        return grafikonDir;
    }
}
