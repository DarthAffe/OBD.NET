using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the fuel trims of bank 1 and 3. Negative values reduce the amount of fuel, positive ones increase it.
/// </summary>
/// <param name="Bank1">The fuel trim of bank 1.</param>
/// <param name="Bank3">The fuel trim of bank 3, or <c>null</c> if the car does not report it. Only few cars have more than two banks.</param>
public readonly record struct FuelTrimBanks1And3(Percentage Bank1, Percentage? Bank3);