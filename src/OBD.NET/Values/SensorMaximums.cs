using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the highest values some sensors of the car can report. They are <c>null</c> if the car uses the range defined by the standard.
/// </summary>
/// <param name="Lambda">The highest air-fuel equivalence ratio of the wide-range oxygen sensors (PIDs 24 to 2B and 34 to 3B).</param>
/// <param name="OxygenSensorVoltage">The highest voltage of the wide-range oxygen sensors (PIDs 24 to 2B).</param>
/// <param name="OxygenSensorCurrent">The highest current of the wide-range oxygen sensors (PIDs 34 to 3B).</param>
/// <param name="IntakeManifoldAbsolutePressure">The highest absolute pressure in the intake manifold (PID 0B).</param>
public readonly record struct SensorMaximums(double? Lambda, Voltage? OxygenSensorVoltage, Current? OxygenSensorCurrent, Pressure? IntakeManifoldAbsolutePressure);