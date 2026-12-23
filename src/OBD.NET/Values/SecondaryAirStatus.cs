namespace OBD.NET.Values;

/// <summary>
/// Defines the commanded status of the secondary air system, which pumps air into the exhaust.
/// </summary>
public enum SecondaryAirStatus
{
    /// <summary>
    /// The car did not report a status.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Upstream of the catalytic converter.
    /// </summary>
    Upstream = 1,

    /// <summary>
    /// Downstream of the catalytic converter.
    /// </summary>
    Downstream = 2,

    /// <summary>
    /// From the outside atmosphere or off.
    /// </summary>
    AtmosphereOrOff = 4,

    /// <summary>
    /// The pump is commanded on for diagnostics.
    /// </summary>
    OnForDiagnostics = 8
}