using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the absolute pressures in the intake manifold, measured by up to two sensors.
/// </summary>
/// <param name="SensorA">The value of sensor A, or <c>null</c> if the car does not report it.</param>
/// <param name="SensorB">The value of sensor B, or <c>null</c> if the car does not report it.</param>
public readonly record struct IntakeManifoldPressures(Pressure? SensorA, Pressure? SensorB);