using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the state of a particulate matter sensor (PM). The sensor collects soot and has to burn it off regularly, during which it can not measure.
/// </summary>
/// <param name="IsMeasuring">Whether the sensor is measuring, or <c>null</c> if the car does not report it.</param>
/// <param name="IsRegenerating">Whether the sensor is burning off the collected soot, or <c>null</c> if the car does not report it.</param>
/// <param name="Output">The normalized output of the sensor, or <c>null</c> if the car does not report it.</param>
public readonly record struct ParticulateMatterSensor(bool? IsMeasuring, bool? IsRegenerating, Percentage? Output);