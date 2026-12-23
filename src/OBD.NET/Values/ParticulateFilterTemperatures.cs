using OBD.NET.Units;

namespace OBD.NET.Values;

/// <summary>
/// Represents the temperatures at the diesel particulate filters (DPF) of up to two banks.
/// </summary>
/// <param name="Bank1Inlet">The temperature at the inlet of bank 1, or <c>null</c> if the car does not report it.</param>
/// <param name="Bank1Outlet">The temperature at the outlet of bank 1, or <c>null</c> if the car does not report it.</param>
/// <param name="Bank2Inlet">The temperature at the inlet of bank 2, or <c>null</c> if the car does not report it.</param>
/// <param name="Bank2Outlet">The temperature at the outlet of bank 2, or <c>null</c> if the car does not report it.</param>
public readonly record struct ParticulateFilterTemperatures(Temperature? Bank1Inlet, Temperature? Bank1Outlet, Temperature? Bank2Inlet, Temperature? Bank2Outlet);