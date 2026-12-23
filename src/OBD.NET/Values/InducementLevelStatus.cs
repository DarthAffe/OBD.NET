namespace OBD.NET.Values;

/// <summary>
/// Defines the state of one level of the system that asks the driver to act if the control of nitrogen oxides (NOx) does not work.
/// </summary>
public enum InducementLevelStatus
{
    /// <summary>
    /// The level is inactive.
    /// </summary>
    Inactive = 0,

    /// <summary>
    /// The level is enabled, but not active yet.
    /// </summary>
    Enabled = 1,

    /// <summary>
    /// The level is active.
    /// </summary>
    Active = 2
}