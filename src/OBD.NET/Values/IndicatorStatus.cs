namespace OBD.NET.Values;

/// <summary>
/// Defines how the malfunction indicator is activated in vehicles that follow the worldwide harmonized OBD rules (WWH-OBD).
/// </summary>
public enum IndicatorStatus
{
    /// <summary>
    /// Activation mode 1: the indicator is off.
    /// </summary>
    Off = 0,

    /// <summary>
    /// Activation mode 2: the indicator is shown on demand.
    /// </summary>
    OnDemand = 1,

    /// <summary>
    /// Activation mode 3 ("short"): the indicator is shown for a short time.
    /// </summary>
    Brief = 2,

    /// <summary>
    /// Activation mode 4: the indicator is shown continuously.
    /// </summary>
    Continuous = 3,

    /// <summary>
    /// The status could not be determined because of an error.
    /// </summary>
    Error = 14
}