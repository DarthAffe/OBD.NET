using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the exhaust pressures of up to two banks.
/// </summary>
/// <param name="Bank1">The pressure of bank 1, or <c>null</c> if the car does not report it.</param>
/// <param name="Bank2">The pressure of bank 2, or <c>null</c> if the car does not report it.</param>
public readonly record struct ExhaustPressures(Pressure? Bank1, Pressure? Bank2);