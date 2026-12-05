namespace GTNSimulator.Data;

/// <summary>
///     Jedna jazda vlaku grafikonu INISS2 po celej trase: vlak, jeho varianta a deň jazdy. Zastavenia rovnakej jazdy
///     v rôznych staniciach majú rovnakú hodnotu, takže sa podľa nej dá vlak sledovať zo stanice do stanice.
/// </summary>
/// <param name="Train">Poradie vlaku v súbore <c>GV.XML</c> grafikonu.</param>
/// <param name="Variant">Poradie varianty vlaku.</param>
/// <param name="Run">Deň jazdy vlaku - deň odchodu z východzej stanice trasy.</param>
public readonly record struct TrainJourney(int Train, int Variant, DateOnly Run);
