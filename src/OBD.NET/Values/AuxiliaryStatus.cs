namespace OBD.NET.Values;

/// <summary>
/// Represents the status of auxiliary inputs and outputs.
/// </summary>
/// <param name="PowerTakeOffActive">Whether the power take-off (PTO), which drives attached machines, is active, or <c>null</c> if the car does not report it.</param>
/// <param name="AutomaticTransmissionInGear">Whether the automatic transmission is in a gear and not in park or neutral, or <c>null</c> if the car does not report it.</param>
/// <param name="ManualTransmissionInGear">Whether the manual transmission is in a gear and not in neutral, or <c>null</c> if the car does not report it.</param>
/// <param name="GlowPlugLampOn">Whether the glow plug lamp is on, or <c>null</c> if the car does not report it.</param>
public readonly record struct AuxiliaryStatus(bool? PowerTakeOffActive, bool? AutomaticTransmissionInGear, bool? ManualTransmissionInGear, bool? GlowPlugLampOn);