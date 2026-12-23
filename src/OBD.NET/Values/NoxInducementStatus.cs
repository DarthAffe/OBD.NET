using System;

namespace OBD.NET.Values;

/// <summary>
/// Represents the state of the system that warns the driver and asks to act if the control of nitrogen oxides (NOx) does not work. The times tell how long the engine has run with the problem.
/// </summary>
/// <param name="WarningActive">Whether the driver is warned, or <c>null</c> if the car does not report it.</param>
/// <param name="LevelOne">The state of the first inducement level, or <c>null</c> if the car does not support it.</param>
/// <param name="LevelTwo">The state of the second inducement level, or <c>null</c> if the car does not support it.</param>
/// <param name="LevelThree">The state of the third inducement level, or <c>null</c> if the car does not support it.</param>
/// <param name="ReagentQualityTime">The time with a reagent of insufficient quality, or <c>null</c> if the car does not report it.</param>
/// <param name="ReagentConsumptionTime">The time with a wrong consumption of the reagent, or <c>null</c> if the car does not report it.</param>
/// <param name="MissingDosingTime">The time without dosing of the reagent, or <c>null</c> if the car does not report it.</param>
/// <param name="EgrValveTime">The time with a problem of the exhaust gas recirculation (EGR) valve, or <c>null</c> if the car does not report it.</param>
/// <param name="MonitoringSystemTime">The time with a malfunction of the system that monitors the NOx control, or <c>null</c> if the car does not report it.</param>
public readonly record struct NoxInducementStatus(bool? WarningActive, InducementLevelStatus? LevelOne, InducementLevelStatus? LevelTwo, InducementLevelStatus? LevelThree, TimeSpan? ReagentQualityTime, TimeSpan? ReagentConsumptionTime, TimeSpan? MissingDosingTime, TimeSpan? EgrValveTime, TimeSpan? MonitoringSystemTime);