using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the state of up to two boost pressure control systems.
/// </summary>
/// <param name="CommandedA">The commanded boost pressure of system A, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualA">The actual boost pressure of system A, or <c>null</c> if the car does not report it.</param>
/// <param name="StatusA">The control status of system A, or <c>null</c> if the car does not report it.</param>
/// <param name="CommandedB">The commanded boost pressure of system B, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualB">The actual boost pressure of system B, or <c>null</c> if the car does not report it.</param>
/// <param name="StatusB">The control status of system B, or <c>null</c> if the car does not report it.</param>
public readonly record struct BoostPressureControl(Pressure? CommandedA, Pressure? ActualA, BoostControlStatus? StatusA, Pressure? CommandedB, Pressure? ActualB, BoostControlStatus? StatusB);