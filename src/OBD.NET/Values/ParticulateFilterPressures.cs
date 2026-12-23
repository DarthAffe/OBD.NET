using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the pressures at the diesel particulate filter (DPF) of one bank.
/// </summary>
/// <param name="Difference">The pressure difference between the inlet and the outlet, or <c>null</c> if the car does not report it.</param>
/// <param name="Inlet">The pressure at the inlet, or <c>null</c> if the car does not report it.</param>
/// <param name="Outlet">The pressure at the outlet, or <c>null</c> if the car does not report it.</param>
public readonly record struct ParticulateFilterPressures(Pressure? Difference, Pressure? Inlet, Pressure? Outlet);