using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the state of up to two injection pressure control systems.
/// </summary>
/// <param name="CommandedA">The commanded injection control pressure of system A, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualA">The actual injection control pressure of system A, or <c>null</c> if the car does not report it.</param>
/// <param name="CommandedB">The commanded injection control pressure of system B, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualB">The actual injection control pressure of system B, or <c>null</c> if the car does not report it.</param>
public readonly record struct InjectionPressureControl(Pressure? CommandedA, Pressure? ActualA, Pressure? CommandedB, Pressure? ActualB);