using System;

namespace OBD.NET.Values;

/// <summary>
/// Defines why the inducement system asks the driver to act.
/// </summary>
[Flags]
public enum InducementReasons
{
    /// <summary>
    /// There is no reason.
    /// </summary>
    None = 0,

    /// <summary>
    /// The level of the reagent is too low.
    /// </summary>
    ReagentLevelTooLow = 1,

    /// <summary>
    /// The reagent is not the correct one.
    /// </summary>
    IncorrectReagent = 2,

    /// <summary>
    /// The consumption of the reagent deviates from the expected one.
    /// </summary>
    ReagentConsumptionDeviation = 4,

    /// <summary>
    /// The emission of nitrogen oxides (NOx) is too high.
    /// </summary>
    NoxEmissionsTooHigh = 8
}