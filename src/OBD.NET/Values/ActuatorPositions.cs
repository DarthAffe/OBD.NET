using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the positions of up to two actuators of the same kind.
/// </summary>
/// <param name="CommandedA">The commanded position of actuator A, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualA">The actual position of actuator A, or <c>null</c> if the car does not report it.</param>
/// <param name="CommandedB">The commanded position of actuator B, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualB">The actual position of actuator B, or <c>null</c> if the car does not report it.</param>
public readonly record struct ActuatorPositions(Percentage? CommandedA, Percentage? ActualA, Percentage? CommandedB, Percentage? ActualB);