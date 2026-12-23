using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the temperatures of a turbocharger. The compressor is on the intake side, the turbine on the exhaust side.
/// </summary>
/// <param name="CompressorInlet">The temperature at the inlet of the compressor, or <c>null</c> if the car does not report it.</param>
/// <param name="CompressorOutlet">The temperature at the outlet of the compressor, or <c>null</c> if the car does not report it.</param>
/// <param name="TurbineInlet">The temperature at the inlet of the turbine, or <c>null</c> if the car does not report it.</param>
/// <param name="TurbineOutlet">The temperature at the outlet of the turbine, or <c>null</c> if the car does not report it.</param>
public readonly record struct TurbochargerTemperatures(Temperature? CompressorInlet, Temperature? CompressorOutlet, Temperature? TurbineInlet, Temperature? TurbineOutlet);