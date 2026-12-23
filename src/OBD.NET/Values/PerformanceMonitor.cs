namespace OBD.NET.Values;

/// <summary>
/// Defines the tests whose usage is counted by the car. Which of them are reported depends on the kind of engine.
/// </summary>
public enum PerformanceMonitor
{
    /// <summary>
    /// Gasoline engines: the catalytic converter of bank 1.
    /// </summary>
    CatalystBank1,

    /// <summary>
    /// Gasoline engines: the catalytic converter of bank 2.
    /// </summary>
    CatalystBank2,

    /// <summary>
    /// Gasoline engines: the oxygen sensors of bank 1.
    /// </summary>
    OxygenSensorBank1,

    /// <summary>
    /// Gasoline engines: the oxygen sensors of bank 2.
    /// </summary>
    OxygenSensorBank2,

    /// <summary>
    /// The exhaust gas recirculation (EGR). For diesel engines this includes the variable valve timing (VVT).
    /// </summary>
    Egr,

    /// <summary>
    /// Gasoline engines: the secondary air system.
    /// </summary>
    SecondaryAirSystem,

    /// <summary>
    /// Gasoline engines: the evaporative system, which keeps fuel vapors from escaping.
    /// </summary>
    EvaporativeSystem,

    /// <summary>
    /// Gasoline engines: the secondary oxygen sensors of bank 1.
    /// </summary>
    SecondaryOxygenSensorBank1,

    /// <summary>
    /// Gasoline engines: the secondary oxygen sensors of bank 2.
    /// </summary>
    SecondaryOxygenSensorBank2,

    /// <summary>
    /// Diesel engines: the catalytic converter for hydrocarbons (NMHC).
    /// </summary>
    NmhcCatalyst,

    /// <summary>
    /// Diesel engines: the catalytic converter for nitrogen oxides (NOx), for example by selective catalytic reduction (SCR).
    /// </summary>
    NoxCatalyst,

    /// <summary>
    /// Diesel engines: the adsorber for nitrogen oxides (NOx).
    /// </summary>
    NoxAdsorber,

    /// <summary>
    /// Diesel engines: the particulate filter.
    /// </summary>
    DieselParticulateFilter,

    /// <summary>
    /// Diesel engines: the exhaust gas sensors.
    /// </summary>
    ExhaustGasSensor,

    /// <summary>
    /// Diesel engines: the boost pressure.
    /// </summary>
    BoostPressure,

    /// <summary>
    /// Diesel engines: the fuel system.
    /// </summary>
    FuelSystem
}