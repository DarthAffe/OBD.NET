namespace OBD.NET.Values;

/// <summary>
/// Represents the status of both fuel systems.
/// </summary>
/// <param name="System1">The state of the first fuel system.</param>
/// <param name="System2">The state of the second fuel system. It is <see cref="FuelSystemState.Inactive"/> if there is only one.</param>
public readonly record struct FuelSystemStatus(FuelSystemState System1, FuelSystemState System2);