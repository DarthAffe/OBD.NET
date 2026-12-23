using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the engine torque at five points of the engine map, as percentages of the reference torque.
/// </summary>
/// <param name="Idle">The torque at idle (point 1).</param>
/// <param name="Point2">The torque at point 2.</param>
/// <param name="Point3">The torque at point 3.</param>
/// <param name="Point4">The torque at point 4.</param>
/// <param name="Point5">The torque at point 5.</param>
public readonly record struct EnginePercentTorquePoints(Percentage Idle, Percentage Point2, Percentage Point3, Percentage Point4, Percentage Point5);