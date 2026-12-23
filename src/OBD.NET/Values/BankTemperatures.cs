using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents temperatures measured by up to two sensors per bank.
/// </summary>
/// <param name="Bank1Sensor1">The value of sensor 1 of bank 1, or <c>null</c> if the car does not report it.</param>
/// <param name="Bank1Sensor2">The value of sensor 2 of bank 1, or <c>null</c> if the car does not report it.</param>
/// <param name="Bank2Sensor1">The value of sensor 1 of bank 2, or <c>null</c> if the car does not report it.</param>
/// <param name="Bank2Sensor2">The value of sensor 2 of bank 2, or <c>null</c> if the car does not report it.</param>
public readonly record struct BankTemperatures(Temperature? Bank1Sensor1, Temperature? Bank1Sensor2, Temperature? Bank2Sensor1, Temperature? Bank2Sensor2);