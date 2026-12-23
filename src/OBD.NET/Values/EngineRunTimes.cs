using System;

namespace OBD.NET.Values;

/// <summary>
/// Represents how long the engine has run over its whole life.
/// </summary>
/// <param name="Total">The total run time, or <c>null</c> if the car does not report it.</param>
/// <param name="Idle">The run time at idle, or <c>null</c> if the car does not report it.</param>
/// <param name="PowerTakeOffActive">The run time with an active power take-off (PTO), which drives attached machines, or <c>null</c> if the car does not report it.</param>
public readonly record struct EngineRunTimes(TimeSpan? Total, TimeSpan? Idle, TimeSpan? PowerTakeOffActive);