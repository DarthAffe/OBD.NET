using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the oxygen measured by a wide-range oxygen sensor.
/// </summary>
/// <param name="Concentration">The share of oxygen in the exhaust gas, or <c>null</c> if the car does not report it.</param>
/// <param name="Lambda">The air-fuel equivalence ratio (lambda), or <c>null</c> if the car does not report it. Values below 1 mean a rich, values above 1 a lean mixture.</param>
public readonly record struct OxygenConcentration(Percentage? Concentration, double? Lambda);