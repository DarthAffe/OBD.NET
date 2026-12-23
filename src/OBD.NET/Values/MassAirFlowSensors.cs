using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the amount of air measured by up to two mass air flow sensors (MAF).
/// </summary>
/// <param name="SensorA">The value of sensor A, or <c>null</c> if the car does not report it.</param>
/// <param name="SensorB">The value of sensor B, or <c>null</c> if the car does not report it.</param>
public readonly record struct MassAirFlowSensors(MassFlow? SensorA, MassFlow? SensorB);