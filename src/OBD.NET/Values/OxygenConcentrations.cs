namespace OBD.NET.Values;

/// <summary>
/// Represents the oxygen measured by up to two wide-range oxygen sensors per bank.
/// </summary>
/// <param name="Bank1Sensor1">The values of sensor 1 of bank 1.</param>
/// <param name="Bank1Sensor2">The values of sensor 2 of bank 1.</param>
/// <param name="Bank2Sensor1">The values of sensor 1 of bank 2.</param>
/// <param name="Bank2Sensor2">The values of sensor 2 of bank 2.</param>
public readonly record struct OxygenConcentrations(OxygenConcentration Bank1Sensor1, OxygenConcentration Bank1Sensor2, OxygenConcentration Bank2Sensor1, OxygenConcentration Bank2Sensor2);