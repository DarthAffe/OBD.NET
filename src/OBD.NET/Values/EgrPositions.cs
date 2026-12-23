using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the positions of up to two exhaust gas recirculation (EGR) systems.
/// </summary>
/// <param name="CommandedA">The commanded position of system A, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualA">The actual position of system A, or <c>null</c> if the car does not report it.</param>
/// <param name="ErrorA">The difference between the actual and the commanded position of system A, or <c>null</c> if the car does not report it. Negative values are less than commanded.</param>
/// <param name="CommandedB">The commanded position of system B, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualB">The actual position of system B, or <c>null</c> if the car does not report it.</param>
/// <param name="ErrorB">The difference between the actual and the commanded position of system B, or <c>null</c> if the car does not report it. Negative values are less than commanded.</param>
public readonly record struct EgrPositions(Percentage? CommandedA, Percentage? ActualA, Percentage? ErrorA, Percentage? CommandedB, Percentage? ActualB, Percentage? ErrorB);