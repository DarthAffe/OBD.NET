using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the mass of the fuel currently used.
/// </summary>
/// <param name="Engine">The fuel used by the engine.</param>
/// <param name="Vehicle">The fuel used by the whole vehicle.</param>
public readonly record struct FuelMassRates(MassFlow Engine, MassFlow Vehicle);