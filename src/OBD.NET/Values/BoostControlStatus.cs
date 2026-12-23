namespace OBD.NET.Values;

/// <summary>
/// Defines how the boost pressure is controlled. In a closed loop the measured value is used for the control, in an open loop it is not.
/// </summary>
public enum BoostControlStatus
{
    /// <summary>
    /// The car did not report a valid status.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Open loop, no fault present.
    /// </summary>
    OpenLoop = 1,

    /// <summary>
    /// Closed loop, no fault present.
    /// </summary>
    ClosedLoop = 2,

    /// <summary>
    /// A fault is present.
    /// </summary>
    Fault = 3
}