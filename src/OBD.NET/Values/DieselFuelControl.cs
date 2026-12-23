namespace OBD.NET.Values;

/// <summary>
/// Represents which parts of a diesel fuel system are controlled in a closed loop, which means that measured values are used for the control.
/// </summary>
/// <param name="FuelPressureClosedLoop">Whether the fuel pressure is controlled in a closed loop, or <c>null</c> if the car does not report it.</param>
/// <param name="InjectionQuantityClosedLoop">Whether the injected amount of fuel is controlled in a closed loop, or <c>null</c> if the car does not report it.</param>
/// <param name="InjectionTimingClosedLoop">Whether the injection timing is controlled in a closed loop, or <c>null</c> if the car does not report it.</param>
/// <param name="IdleFuelBalanceClosedLoop">Whether the balance of the fuel between the cylinders at idle is controlled in a closed loop, or <c>null</c> if the car does not report it.</param>
public readonly record struct DieselFuelControl(bool? FuelPressureClosedLoop, bool? InjectionQuantityClosedLoop, bool? InjectionTimingClosedLoop, bool? IdleFuelBalanceClosedLoop);