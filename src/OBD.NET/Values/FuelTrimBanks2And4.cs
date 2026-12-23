using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the fuel trims of bank 2 and 4. Negative values reduce the amount of fuel, positive ones increase it.
/// </summary>
/// <param name="Bank2">The fuel trim of bank 2.</param>
/// <param name="Bank4">The fuel trim of bank 4, or <c>null</c> if the car does not report it. Only few cars have more than two banks.</param>
public readonly record struct FuelTrimBanks2And4(Percentage Bank2, Percentage? Bank4);