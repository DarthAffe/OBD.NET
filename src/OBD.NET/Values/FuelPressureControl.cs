using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the state of up to two fuel pressure control systems.
/// </summary>
/// <param name="CommandedA">The commanded fuel rail pressure of system A, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualA">The actual fuel rail pressure of system A, or <c>null</c> if the car does not report it.</param>
/// <param name="TemperatureA">The fuel rail temperature of system A, or <c>null</c> if the car does not report it.</param>
/// <param name="CommandedB">The commanded fuel rail pressure of system B, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualB">The actual fuel rail pressure of system B, or <c>null</c> if the car does not report it.</param>
/// <param name="TemperatureB">The fuel rail temperature of system B, or <c>null</c> if the car does not report it.</param>
public readonly record struct FuelPressureControl(Pressure? CommandedA, Pressure? ActualA, Temperature? TemperatureA, Pressure? CommandedB, Pressure? ActualB, Temperature? TemperatureB);