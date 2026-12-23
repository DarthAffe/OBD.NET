namespace OBD.NET.Values;

/// <summary>
/// Defines the fuels a car can use.
/// </summary>
public enum FuelType
{
    /// <summary>
    /// The car did not report a fuel.
    /// </summary>
    NotAvailable = 0,

    /// <summary>
    /// Gasoline.
    /// </summary>
    Gasoline = 1,

    /// <summary>
    /// Methanol.
    /// </summary>
    Methanol = 2,

    /// <summary>
    /// Ethanol.
    /// </summary>
    Ethanol = 3,

    /// <summary>
    /// Diesel.
    /// </summary>
    Diesel = 4,

    /// <summary>
    /// Liquefied petroleum gas (LPG).
    /// </summary>
    Lpg = 5,

    /// <summary>
    /// Compressed natural gas (CNG).
    /// </summary>
    Cng = 6,

    /// <summary>
    /// Propane.
    /// </summary>
    Propane = 7,

    /// <summary>
    /// Electricity.
    /// </summary>
    Electric = 8,

    /// <summary>
    /// Bi-fuel car running on gasoline.
    /// </summary>
    BifuelGasoline = 9,

    /// <summary>
    /// Bi-fuel car running on methanol.
    /// </summary>
    BifuelMethanol = 10,

    /// <summary>
    /// Bi-fuel car running on ethanol.
    /// </summary>
    BifuelEthanol = 11,

    /// <summary>
    /// Bi-fuel car running on liquefied petroleum gas (LPG).
    /// </summary>
    BifuelLpg = 12,

    /// <summary>
    /// Bi-fuel car running on compressed natural gas (CNG).
    /// </summary>
    BifuelCng = 13,

    /// <summary>
    /// Bi-fuel car running on propane.
    /// </summary>
    BifuelPropane = 14,

    /// <summary>
    /// Bi-fuel car running on electricity.
    /// </summary>
    BifuelElectric = 15,

    /// <summary>
    /// Bi-fuel car running on electricity and the combustion engine.
    /// </summary>
    BifuelElectricAndCombustion = 16,

    /// <summary>
    /// Hybrid car running on gasoline.
    /// </summary>
    HybridGasoline = 17,

    /// <summary>
    /// Hybrid car running on ethanol.
    /// </summary>
    HybridEthanol = 18,

    /// <summary>
    /// Hybrid car running on diesel.
    /// </summary>
    HybridDiesel = 19,

    /// <summary>
    /// Hybrid car running on electricity.
    /// </summary>
    HybridElectric = 20,

    /// <summary>
    /// Hybrid car running on electricity and the combustion engine.
    /// </summary>
    HybridElectricAndCombustion = 21,

    /// <summary>
    /// Hybrid car recovering energy.
    /// </summary>
    HybridRegenerative = 22,

    /// <summary>
    /// Bi-fuel car running on diesel.
    /// </summary>
    BifuelDiesel = 23
}