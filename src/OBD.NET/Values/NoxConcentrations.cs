namespace OBD.NET.Values;

/// <summary>
/// Represents the concentrations of nitrogen oxides (NOx) in the exhaust gas in parts per million (ppm), measured by up to two sensors per bank.
/// </summary>
/// <param name="Bank1Sensor1">The value of sensor 1 of bank 1, or <c>null</c> if the car does not report it or the sensor is not ready.</param>
/// <param name="Bank1Sensor2">The value of sensor 2 of bank 1, or <c>null</c> if the car does not report it or the sensor is not ready.</param>
/// <param name="Bank2Sensor1">The value of sensor 1 of bank 2, or <c>null</c> if the car does not report it or the sensor is not ready.</param>
/// <param name="Bank2Sensor2">The value of sensor 2 of bank 2, or <c>null</c> if the car does not report it or the sensor is not ready.</param>
public readonly record struct NoxConcentrations(int? Bank1Sensor1, int? Bank1Sensor2, int? Bank2Sensor1, int? Bank2Sensor2);