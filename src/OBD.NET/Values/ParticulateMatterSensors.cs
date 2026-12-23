namespace OBD.NET.Values;

/// <summary>
/// Represents the state of the particulate matter sensors (PM) of up to two banks.
/// </summary>
/// <param name="Bank1">The sensor of bank 1.</param>
/// <param name="Bank2">The sensor of bank 2.</param>
public readonly record struct ParticulateMatterSensors(ParticulateMatterSensor Bank1, ParticulateMatterSensor Bank2);