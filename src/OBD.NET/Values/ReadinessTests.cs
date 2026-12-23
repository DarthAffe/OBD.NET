using System;

namespace OBD.NET.Values;

/// <summary>
/// Defines the tests a car uses to check its own emission control. Which of them exist depends on the car and the kind of engine.
/// </summary>
[Flags]
public enum ReadinessTests
{
    /// <summary>
    /// No tests.
    /// </summary>
    None = 0,

    /// <summary>
    /// Misfires of the engine.
    /// </summary>
    Misfire = 1 << 0,

    /// <summary>
    /// The fuel system.
    /// </summary>
    FuelSystem = 1 << 1,

    /// <summary>
    /// Other components that influence the emissions, such as sensors.
    /// </summary>
    Components = 1 << 2,

    /// <summary>
    /// The exhaust gas recirculation (EGR), the variable valve timing (VVT) or both.
    /// </summary>
    Egr = 1 << 3,

    /// <summary>
    /// Gasoline engines: the catalytic converter.
    /// </summary>
    Catalyst = 1 << 4,

    /// <summary>
    /// Gasoline engines: the heated catalytic converter.
    /// </summary>
    HeatedCatalyst = 1 << 5,

    /// <summary>
    /// Gasoline engines: the evaporative system, which keeps fuel vapors from escaping.
    /// </summary>
    EvaporativeSystem = 1 << 6,

    /// <summary>
    /// Gasoline engines: the secondary air system.
    /// </summary>
    SecondaryAirSystem = 1 << 7,

    /// <summary>
    /// Gasoline engines: the particulate filter. The standard added this later, before that it was reserved. Some tools call it A/C refrigerant.
    /// </summary>
    GasolineParticulateFilter = 1 << 8,

    /// <summary>
    /// Gasoline engines: the oxygen sensors.
    /// </summary>
    OxygenSensor = 1 << 9,

    /// <summary>
    /// Gasoline engines: the heaters of the oxygen sensors.
    /// </summary>
    OxygenSensorHeater = 1 << 10,

    /// <summary>
    /// Diesel engines: the catalytic converter for hydrocarbons (NMHC).
    /// </summary>
    NmhcCatalyst = 1 << 11,

    /// <summary>
    /// Diesel engines: the aftertreatment of nitrogen oxides (NOx), for example by selective catalytic reduction (SCR).
    /// </summary>
    NoxAftertreatment = 1 << 12,

    /// <summary>
    /// Diesel engines: the boost pressure.
    /// </summary>
    BoostPressure = 1 << 13,

    /// <summary>
    /// Diesel engines: the exhaust gas sensors.
    /// </summary>
    ExhaustGasSensor = 1 << 14,

    /// <summary>
    /// Diesel engines: the particulate filter.
    /// </summary>
    DieselParticulateFilter = 1 << 15
}