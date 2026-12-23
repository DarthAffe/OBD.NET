namespace OBD.NET.Commands;

/// <summary>
/// Represents the lowest and highest possible value, for example to scale a gauge.
/// </summary>
/// <typeparam name="T">The type of the values.</typeparam>
/// <param name="Minimum">The lowest possible value.</param>
/// <param name="Maximum">The highest possible value.</param>
public sealed record ValueRange<T>(T Minimum, T Maximum);