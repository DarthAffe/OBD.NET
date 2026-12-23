namespace OBD.NET.Values;

/// <summary>
/// Defines how a fuel system is controlled. In a closed loop the oxygen sensors are used to adjust the amount of fuel, in an open loop they are not.
/// </summary>
public enum FuelSystemState
{
    /// <summary>
    /// The engine is off or the fuel system does not exist.
    /// </summary>
    Inactive = 0,

    /// <summary>
    /// Open loop, because the engine is not warm enough yet.
    /// </summary>
    OpenLoopEngineCold = 1,

    /// <summary>
    /// Closed loop, using the oxygen sensors.
    /// </summary>
    ClosedLoop = 2,

    /// <summary>
    /// Open loop, because of the engine load or because the fuel is cut while decelerating.
    /// </summary>
    OpenLoopLoadOrDeceleration = 4,

    /// <summary>
    /// Open loop, because of a system failure.
    /// </summary>
    OpenLoopSystemFailure = 8,

    /// <summary>
    /// Closed loop, using at least one oxygen sensor, but with a fault in the feedback system.
    /// </summary>
    ClosedLoopWithFault = 16
}