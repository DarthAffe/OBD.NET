using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the values of a conventional oxygen sensor.
/// </summary>
/// <param name="Voltage">The voltage of the sensor.</param>
/// <param name="ShortTermFuelTrim">The short term fuel trim of the sensor, or <c>null</c> if the sensor is not used to calculate it.</param>
public readonly record struct OxygenSensorVoltage(Voltage Voltage, Percentage? ShortTermFuelTrim);