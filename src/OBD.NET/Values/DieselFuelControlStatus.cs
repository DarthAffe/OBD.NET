namespace OBD.NET.Values;

/// <summary>
/// Represents how up to two diesel fuel systems are controlled.
/// </summary>
/// <param name="System1">The state of system 1.</param>
/// <param name="System2">The state of system 2.</param>
public readonly record struct DieselFuelControlStatus(DieselFuelControl System1, DieselFuelControl System2);