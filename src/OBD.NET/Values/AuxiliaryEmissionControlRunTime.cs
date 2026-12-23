using System;

namespace OBD.NET.Values;

/// <summary>
/// Represents how long the engine has run with an active auxiliary emission control device (AECD). Such a device reduces the effect of the emission control, for example to protect the engine.
/// </summary>
/// <param name="Device">The number of the device, starting with 1.</param>
/// <param name="Timer1">The time of the first timer. Devices with several levels use it for the lower ones.</param>
/// <param name="Timer2">The time of the second timer. Devices with several levels use it for the higher ones.</param>
public readonly record struct AuxiliaryEmissionControlRunTime(int Device, TimeSpan Timer1, TimeSpan Timer2);