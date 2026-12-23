namespace OBD.NET.Values;

/// <summary>
/// Defines how a diesel particulate filter (DPF) burns the collected soot.
/// </summary>
public enum ParticulateFilterRegenerationType
{
    /// <summary>
    /// The exhaust gas is hot enough on its own.
    /// </summary>
    Passive = 0,

    /// <summary>
    /// The engine heats up the exhaust gas on purpose.
    /// </summary>
    Active = 1
}