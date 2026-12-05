using ToolsCore.Iniss2.Grafikon;

namespace GTNSimulator.Data;

/// <summary>
///     Stanica INISS2 na výber.
/// </summary>
/// <param name="Group">Názov grafikonu.</param>
/// <param name="Name">Názov priečinka stanice.</param>
/// <param name="Directory">Priečinok stanice.</param>
/// <param name="Number">Číslo stanice SR70.</param>
/// <param name="Flags">Druh stanice zo zoznamu grafikonov.</param>
public sealed record Iniss2Station(string Group, string Name, string Directory, int Number = 0, DirListItemFlags Flags = DirListItemFlags.None)
{
    /// <summary>
    ///     Stanica je zastávka (<c>ZASTAVKA</c>) - nemá vlastné zabezpečovacie zariadenie, takže správy GTN neposiela.
    ///     Koľaj a udalosť jej server dosadí z odchodu predchádzajúcej stanice.
    /// </summary>
    public bool IsStop => Flags.HasFlag(DirListItemFlags.Stop);

    /// <inheritdoc />
    public override string ToString() => Group + " / " + Name;
}
