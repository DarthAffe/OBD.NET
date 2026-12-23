using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the state of up to two turbochargers with variable geometry (VGT).
/// </summary>
/// <param name="CommandedA">The commanded vane position of turbocharger A, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualA">The actual vane position of turbocharger A, or <c>null</c> if the car does not report it.</param>
/// <param name="StatusA">The control status of turbocharger A, or <c>null</c> if the car does not report it.</param>
/// <param name="CommandedB">The commanded vane position of turbocharger B, or <c>null</c> if the car does not report it.</param>
/// <param name="ActualB">The actual vane position of turbocharger B, or <c>null</c> if the car does not report it.</param>
/// <param name="StatusB">The control status of turbocharger B, or <c>null</c> if the car does not report it.</param>
public readonly record struct VariableGeometryTurboControl(Percentage? CommandedA, Percentage? ActualA, BoostControlStatus? StatusA, Percentage? CommandedB, Percentage? ActualB, BoostControlStatus? StatusB);