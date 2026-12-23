namespace OBD.NET.Values;

/// <summary>
/// Defines the lists of trouble codes an ECU has.
/// </summary>
public enum TroubleCodeKind
{
    /// <summary>
    /// Confirmed problems. These are the codes that belong to the check-engine light (MIL).
    /// </summary>
    Stored,

    /// <summary>
    /// Problems that were found during the current or the last drive cycle, but are not confirmed yet.
    /// </summary>
    Pending,

    /// <summary>
    /// Confirmed problems that can't be cleared with a tool. The ECU removes them itself after it has checked that the problem is gone. Older cars don't have this list.
    /// </summary>
    Permanent
}