using ToolsCore.Iniss2.Grafikon;

namespace GTNSimulator.Data;

/// <summary>
///     Zastavenie z grafikonu INISS2 k vlaku simulátora.
/// </summary>
/// <param name="Call">Zastavenie.</param>
/// <param name="DayOffset">O koľko dní po dni jazdy vlaku ide vlak stanicou.</param>
/// <param name="GrafikonTrain">Poradie vlaku v súbore <c>GV.XML</c> - viď <see cref="TrainJourney" />.</param>
/// <param name="Variant">Poradie varianty vlaku.</param>
internal sealed record Iniss2TrainCall(StationCall Call, int DayOffset, int GrafikonTrain, int Variant);
