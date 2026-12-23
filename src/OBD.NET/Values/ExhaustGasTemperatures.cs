using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the exhaust gas temperatures (EGT) of one bank, measured by up to four sensors.
/// </summary>
/// <param name="Sensor1">The value of sensor 1, or <c>null</c> if the car does not report it.</param>
/// <param name="Sensor2">The value of sensor 2, or <c>null</c> if the car does not report it.</param>
/// <param name="Sensor3">The value of sensor 3, or <c>null</c> if the car does not report it.</param>
/// <param name="Sensor4">The value of sensor 4, or <c>null</c> if the car does not report it.</param>
public readonly record struct ExhaustGasTemperatures(Temperature? Sensor1, Temperature? Sensor2, Temperature? Sensor3, Temperature? Sensor4);