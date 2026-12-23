using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the concentrations of particulate matter (PM) in the exhaust gas of up to two banks.
/// </summary>
/// <param name="Bank1">The value of bank 1, or <c>null</c> if the car does not report it.</param>
/// <param name="Bank2">The value of bank 2, or <c>null</c> if the car does not report it.</param>
public readonly record struct ParticulateMatterConcentrations(MassConcentration? Bank1, MassConcentration? Bank2);