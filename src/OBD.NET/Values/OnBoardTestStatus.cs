namespace OBD.NET.Values;

/// <summary>
/// Defines the possible outcomes of an on-board test.
/// </summary>
public enum OnBoardTestStatus
{
    /// <summary>
    /// There is nothing to compare: the ECU has only sent zeros, which usually means that the test was not completed yet, or the value is a constant without limits.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// The value is within the limits.
    /// </summary>
    Passed = 1,

    /// <summary>
    /// The value is outside of the limits.
    /// </summary>
    Failed = 2
}