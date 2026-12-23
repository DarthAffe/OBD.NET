using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the rotational speeds of up to two turbochargers.
/// </summary>
/// <param name="TurbochargerA">The speed of turbocharger A, or <c>null</c> if the car does not report it.</param>
/// <param name="TurbochargerB">The speed of turbocharger B, or <c>null</c> if the car does not report it.</param>
public readonly record struct TurbochargerSpeeds(RotationalSpeed? TurbochargerA, RotationalSpeed? TurbochargerB);