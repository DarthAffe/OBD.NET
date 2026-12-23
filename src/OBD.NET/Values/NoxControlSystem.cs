using System;
using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the state of the system that reduces nitrogen oxides (NOx) with a reagent such as AdBlue.
/// </summary>
/// <param name="ReagentConsumption">The average consumption of the reagent, or <c>null</c> if the car does not report it.</param>
/// <param name="DemandedReagentConsumption">The average demanded consumption of the reagent, or <c>null</c> if the car does not report it.</param>
/// <param name="ReagentTankLevel">The level of the reagent tank, or <c>null</c> if the car does not report it.</param>
/// <param name="WarningRunTime">The time the engine has run with an active NOx warning, or <c>null</c> if the car does not report it.</param>
public readonly record struct NoxControlSystem(VolumeFlow? ReagentConsumption, VolumeFlow? DemandedReagentConsumption, Percentage? ReagentTankLevel, TimeSpan? WarningRunTime);