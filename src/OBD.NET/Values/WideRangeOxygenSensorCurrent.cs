using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the values of a wide-range oxygen sensor that is measured by its current.
/// </summary>
/// <param name="Lambda">The air-fuel equivalence ratio. 1 is the ideal mixture, lower values are rich and higher ones lean.</param>
/// <param name="Current">The current of the sensor.</param>
public readonly record struct WideRangeOxygenSensorCurrent(double Lambda, Current Current);