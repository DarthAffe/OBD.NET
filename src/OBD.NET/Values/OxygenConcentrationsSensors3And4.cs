namespace OBD.NET.Values;

/// <summary>
/// Represents the oxygen measured by the wide-range oxygen sensors 3 and 4 of each bank.
/// </summary>
/// <param name="Bank1Sensor3">The values of sensor 3 of bank 1.</param>
/// <param name="Bank1Sensor4">The values of sensor 4 of bank 1.</param>
/// <param name="Bank2Sensor3">The values of sensor 3 of bank 2.</param>
/// <param name="Bank2Sensor4">The values of sensor 4 of bank 2.</param>
public readonly record struct OxygenConcentrationsSensors3And4(OxygenConcentration Bank1Sensor3, OxygenConcentration Bank1Sensor4, OxygenConcentration Bank2Sensor3, OxygenConcentration Bank2Sensor4);