namespace OBD.NET.Values;

/// <summary>
/// Defines how the malfunction indicator shows malfunctions in vehicles that follow the worldwide harmonized OBD rules (WWH-OBD).
/// </summary>
public enum IndicatorDisplayStrategy
{
    /// <summary>
    /// The indicator does not tell malfunctions apart by their severity.
    /// </summary>
    Nondiscriminatory = 0,

    /// <summary>
    /// The indicator tells malfunctions apart by their severity.
    /// </summary>
    Discriminatory = 1
}