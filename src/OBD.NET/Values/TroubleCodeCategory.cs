namespace OBD.NET.Values;

/// <summary>
/// Defines the part of the car a trouble code belongs to.
/// </summary>
public enum TroubleCodeCategory
{
    /// <summary>
    /// The engine and the transmission. The codes start with P.
    /// </summary>
    Powertrain = 0,

    /// <summary>
    /// The chassis, for example the brakes. The codes start with C.
    /// </summary>
    Chassis = 1,

    /// <summary>
    /// The body, for example the airbags. The codes start with B.
    /// </summary>
    Body = 2,

    /// <summary>
    /// The communication between the ECUs. The codes start with U.
    /// </summary>
    Network = 3
}