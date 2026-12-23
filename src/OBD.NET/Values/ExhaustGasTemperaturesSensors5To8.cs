using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the exhaust gas temperatures (EGT) of one bank, measured by the sensors 5 to 8.
/// </summary>
/// <param name="Sensor5">The value of sensor 5, or <c>null</c> if the car does not report it.</param>
/// <param name="Sensor6">The value of sensor 6, or <c>null</c> if the car does not report it.</param>
/// <param name="Sensor7">The value of sensor 7, or <c>null</c> if the car does not report it.</param>
/// <param name="Sensor8">The value of sensor 8, or <c>null</c> if the car does not report it.</param>
public readonly record struct ExhaustGasTemperaturesSensors5To8(Temperature? Sensor5, Temperature? Sensor6, Temperature? Sensor7, Temperature? Sensor8);