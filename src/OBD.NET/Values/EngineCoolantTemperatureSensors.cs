using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the engine coolant temperature measured by up to two sensors.
/// </summary>
/// <param name="Sensor1">The value of sensor 1, or <c>null</c> if the car does not report it.</param>
/// <param name="Sensor2">The value of sensor 2, or <c>null</c> if the car does not report it.</param>
public readonly record struct EngineCoolantTemperatureSensors(Temperature? Sensor1, Temperature? Sensor2);