namespace GTNSimulator.Headless;

/// <summary>
///     Regresný beh nemôže pokračovať - správa je pre obsluhu (jazyk programu), beh skončí kódom 2.
/// </summary>
public sealed class HeadlessException : Exception
{
    /// <summary>
    ///     Vytvorí výnimku.
    /// </summary>
    public HeadlessException()
    {
    }

    /// <summary>
    ///     Vytvorí výnimku so správou.
    /// </summary>
    /// <param name="message">Správa pre obsluhu.</param>
    public HeadlessException(string message) : base(message)
    {
    }

    /// <summary>
    ///     Vytvorí výnimku so správou a príčinou.
    /// </summary>
    /// <param name="message">Správa pre obsluhu.</param>
    /// <param name="innerException">Príčina.</param>
    public HeadlessException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
