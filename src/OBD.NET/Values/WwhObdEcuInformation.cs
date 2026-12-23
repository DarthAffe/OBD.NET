using System;

namespace OBD.NET.Values;

/// <summary>
/// Represents the state of a single ECU, as defined by the worldwide harmonized OBD rules (WWH-OBD).
/// </summary>
/// <param name="IndicatorStatus">How the ECU activates the malfunction indicator, or <c>null</c> if the car does not report it.</param>
/// <param name="ContinuousIndicatorTime">How long the engine has run with a malfunction indicator continuously shown by the ECU.</param>
/// <param name="HighestB1Time">The highest B1 counter of the ECU. These counters measure how long the engine has run with a malfunction of the class B1.</param>
public readonly record struct WwhObdEcuInformation(IndicatorStatus? IndicatorStatus, TimeSpan ContinuousIndicatorTime, TimeSpan HighestB1Time);