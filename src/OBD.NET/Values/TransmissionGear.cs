namespace OBD.NET.Values;

/// <summary>
/// Represents the gear the transmission is in.
/// </summary>
/// <param name="Gear">The number of the gear, or <c>null</c> if the car does not report it. 0 means neutral.</param>
/// <param name="Ratio">The ratio between the speeds of the input and the output shaft of the transmission, or <c>null</c> if the car does not report it. Can be meaningless while the car is not moving.</param>
public readonly record struct TransmissionGear(int? Gear, double? Ratio);