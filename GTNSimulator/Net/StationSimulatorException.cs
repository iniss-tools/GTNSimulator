namespace GTNSimulator.Net;

/// <summary>
///     StationSimulator neodpovedá alebo požiadavku odmietol - správa je pre obsluhu (jazyk programu).
/// </summary>
public sealed class StationSimulatorException : Exception
{
    /// <summary>
    ///     Vytvorí výnimku.
    /// </summary>
    public StationSimulatorException()
    {
    }

    /// <summary>
    ///     Vytvorí výnimku so správou.
    /// </summary>
    /// <param name="message">Správa pre obsluhu.</param>
    public StationSimulatorException(string message) : base(message)
    {
    }

    /// <summary>
    ///     Vytvorí výnimku so správou a príčinou.
    /// </summary>
    /// <param name="message">Správa pre obsluhu.</param>
    /// <param name="innerException">Príčina.</param>
    public StationSimulatorException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
