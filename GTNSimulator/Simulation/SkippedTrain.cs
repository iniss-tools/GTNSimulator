using GVDEditor.Domain.Entities;
using GTNSimulator.Data;

namespace GTNSimulator.Simulation;

/// <summary>
///     Vlak, o ktorom plánovanie nič neposiela - dvojité číslo alebo autobus.
/// </summary>
/// <param name="Train">Vlak z grafikonu stanice.</param>
/// <param name="Station">Stanica.</param>
public sealed record SkippedTrain(Train Train, GvdData Station);
