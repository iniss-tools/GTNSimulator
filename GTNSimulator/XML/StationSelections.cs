using GTNSimulator.Data;
using System.Xml;
using System.Xml.Schema;
using System.Xml.Serialization;

namespace GTNSimulator.XML;

/// <summary>
///     Naposledy vybrané stanice každého grafikonu INISS2. V <c>config.xml</c> je každý grafikon prvok
///     <c>&lt;Grafikon dir="C:\INISS2\Server\Data\GVD"&gt;5400010,5400015&lt;/Grafikon&gt;</c>.
/// </summary>
public sealed class StationSelections : IXmlSerializable
{
    private const string ElementGrafikon = "Grafikon";
    private const string AttrDir = "dir";

    private readonly Dictionary<string, List<int>> _grafikons = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Vybrané stanice grafikonu.
    /// </summary>
    /// <param name="grafikonDir">Priečinok grafikonu.</param>
    /// <returns>Čísla staníc, prázdne, ak sa v grafikone ešte nevyberalo.</returns>
    public IReadOnlyList<int> Get(string grafikonDir) =>
        _grafikons.TryGetValue(Key(grafikonDir), out var stations) ? stations.ToList() : [];

    /// <summary>
    ///     Stanice, ktoré sa naposledy simulovali - výber sa pamätá pre každý grafikon.
    /// </summary>
    /// <param name="stations">Stanice nájdené v otváranom priečinku.</param>
    /// <returns>Zapamätané stanice v poradí nájdených.</returns>
    public List<Iniss2Station> Remembered(IReadOnlyList<Iniss2Station> stations)
    {
        ArgumentNullException.ThrowIfNull(stations);

        return stations.Where(station => Get(StationResolver.GrafikonOf(station)).Contains(station.Number)).ToList();
    }

    /// <summary>
    ///     Zapamätá si vybrané stanice grafikonu.
    /// </summary>
    /// <param name="grafikonDir">Priečinok grafikonu.</param>
    /// <param name="stations">Čísla staníc.</param>
    public void Set(string grafikonDir, IEnumerable<int> stations)
    {
        var list = stations.Distinct().ToList();

        if (list.Count == 0)
            _grafikons.Remove(Key(grafikonDir));
        else
            _grafikons[Key(grafikonDir)] = list;
    }

    /// <summary>
    ///     Nezávislá kópia.
    /// </summary>
    /// <returns>Kópia.</returns>
    public StationSelections Clone()
    {
        var copy = new StationSelections();
        foreach (var (dir, stations) in _grafikons)
            copy._grafikons[dir] = stations.ToList();

        return copy;
    }

    private static string Key(string dir) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));

    XmlSchema? IXmlSerializable.GetSchema() => null;

    void IXmlSerializable.ReadXml(XmlReader reader)
    {
        _grafikons.Clear();
        var empty = reader.IsEmptyElement;
        reader.ReadStartElement();
        if (empty)
            return;

        reader.MoveToContent();
        while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == ElementGrafikon && reader.GetAttribute(AttrDir) is { Length: > 0 } dir)
            {
                var stations = reader.ReadElementContentAsString()
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(text => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0)
                    .Where(number => number > 0);
                try
                {
                    Set(dir, stations);
                }
                catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    // neplatna cesta v rucne upravenom subore - vyber sa zabudne
                }
            }
            else if (reader.NodeType == XmlNodeType.Element)
            {
                reader.Skip();
            }
            else
            {
                reader.Read();
            }

            reader.MoveToContent();
        }

        reader.ReadEndElement();
    }

    void IXmlSerializable.WriteXml(XmlWriter writer)
    {
        foreach (var (dir, stations) in _grafikons.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            writer.WriteStartElement(ElementGrafikon);
            writer.WriteAttributeString(AttrDir, dir);
            writer.WriteString(string.Join(",", stations.Select(number => number.ToString(CultureInfo.InvariantCulture))));
            writer.WriteEndElement();
        }
    }
}
