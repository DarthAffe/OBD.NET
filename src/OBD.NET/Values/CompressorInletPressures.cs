using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the pressures at the inlet of the turbocharger compressor, measured by up to two sensors.
/// </summary>
/// <param name="SensorA">The value of sensor A, or <c>null</c> if the car does not report it.</param>
/// <param name="SensorB">The value of sensor B, or <c>null</c> if the car does not report it.</param>
public readonly record struct CompressorInletPressures(Pressure? SensorA, Pressure? SensorB);