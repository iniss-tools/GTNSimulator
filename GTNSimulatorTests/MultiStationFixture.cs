using System.Globalization;
using GTNSimulator.Data;
using ToolsCore.Iniss.Tools;

namespace GTNSimulatorTests;

/// <summary>
///     Fiktívny server INISS2 v dočasnom priečinku s grafikonom troch staníc za sebou:
///     Lipovec (A), Horany (B) a Javorina (C). Vlak 1001 ide A 8:00 → B 8:20/8:22 → C 8:40, vlak 2002 opačne
///     C 10:00 → B 10:15/10:16 → A 10:30, vlak 3003 z B 8:00 do C 8:15, nočný vlak 9009 A 23:50 → B 0:10/0:12 → C 0:30
///     a autobus 6006 z A do B.
/// </summary>
internal sealed class MultiStationFixture
{
    public const int A = 5400010;
    public const int B = 5400015;
    public const int C = 5400020;

    // pondelok v obdobi vlakov
    public static readonly DateTime Monday = new(2030, 1, 7);

    private readonly string _serverDir;

    public string DataDir => Path.Combine(_serverDir, "Data");

    public string DirOf(string station) => Path.Combine(DataDir, "2030", station);

    public MultiStationFixture()
    {
        _serverDir = Path.Combine(Path.GetTempPath(), "MultiStationTests-" + Guid.NewGuid().ToString("N"), "Server");

        Write("Config.xml", """<INISSCFG GTNPort="1090" />""");
        Write("DirList.xml", $"""<DL><g n="2030"><i s="{A}" d="01 Lipovec" /><i s="{B}" d="02 Horany" /><i s="{C}" d="03 Javorina" /></g></DL>""");

        foreach (var (number, name) in new[] { (A, "01 Lipovec"), (B, "02 Horany"), (C, "03 Javorina") })
        {
            Write($@"2030\{name}\SR70.TXT", number.ToString(CultureInfo.InvariantCulture) + "\r\n");
            Write($@"2030\{name}\PositionsDef.xml", """
                <POZICE>
                  <pos k="1" n="1" tabkolej="1" zvukkolej="0100" />
                  <pos k="2" n="2" tabkolej="2" zvukkolej="0200" />
                </POZICE>
                """);
            Write($@"2030\{name}\Positions.xml", "<POZICESPOJU />");
        }

        Write(@"2030\GV.XML", $"""
            <GV f="1" l="C">
              <s>{A}</s>
              <s>{B}</s>
              <s>{C}</s>
              <v o="2030-01-07" d="2030-01-20">
                <v>
                  <z c="{A}" o="480" f="Z" dcv="1001" dv="Os" />
                  <z c="{B}" p="500" o="502" f="Z" />
                  <z c="{C}" p="520" f="Z" />
                </v>
              </v>
              <v o="2030-01-07" d="2030-01-20">
                <v>
                  <z c="{C}" o="600" f="Z" dcv="2002" dv="Os" />
                  <z c="{B}" p="615" o="616" f="Z" />
                  <z c="{A}" p="630" f="Z" />
                </v>
              </v>
              <v o="2030-01-07" d="2030-01-20">
                <v>
                  <z c="{B}" o="480" f="Z" dcv="3003" dv="Os" />
                  <z c="{C}" p="495" f="Z" />
                </v>
              </v>
              <v o="2030-01-07" d="2030-01-20">
                <v>
                  <z c="{A}" o="1430" f="Z" dcv="9009" dv="R" />
                  <z c="{B}" p="10" cp="1" o="12" co="1" f="Z" />
                  <z c="{C}" p="30" cp="1" f="Z" />
                </v>
              </v>
              <v o="2030-01-07" d="2030-01-20">
                <v>
                  <z c="{A}" o="700" f="Z" dcv="6006" dv="Bus" />
                  <z c="{B}" p="720" f="Z" />
                </v>
              </v>
            </GV>
            """);
    }

    /// <summary>
    ///     Zmaže dočasný priečinok servera.
    /// </summary>
    public void Delete() => Directory.Delete(Path.GetDirectoryName(_serverDir)!, true);

    private void Write(string relativeFile, string text)
    {
        var file = Path.Combine(DataDir, relativeFile);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text, Encodings.Win1250);
    }

    public GvdStations Read(params string[] stations) => Iniss2GvdReader.ReadMany(stations.Select(DirOf).ToList());

    public GvdStations ReadAll() => Read("01 Lipovec", "02 Horany", "03 Javorina");
}
