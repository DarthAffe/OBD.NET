using System;

namespace OBD.NET.Values;

/// <summary>
/// Represents the state of the whole vehicle, as defined by the worldwide harmonized OBD rules (WWH-OBD).
/// </summary>
/// <param name="DisplayStrategy">How the malfunction indicator shows malfunctions, or <c>null</c> if the car does not report it.</param>
/// <param name="IndicatorStatus">How the malfunction indicator is activated, or <c>null</c> if the car does not report it.</param>
/// <param name="AllMonitorsComplete">Whether all monitors of the emission system are complete.</param>
/// <param name="ContinuousIndicatorTime">How long the engine has run with a continuously shown malfunction indicator.</param>
public readonly record struct WwhObdVehicleInformation(IndicatorDisplayStrategy? DisplayStrategy, IndicatorStatus? IndicatorStatus, bool AllMonitorsComplete, TimeSpan ContinuousIndicatorTime);