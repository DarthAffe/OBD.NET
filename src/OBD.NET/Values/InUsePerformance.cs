using System.Collections.Generic;

namespace OBD.NET.Values;

/// <summary>
/// Contains counters that tell how often the car has tested its own emission control while it was driven (in-use performance tracking).
/// </summary>
/// <param name="conditionsCount">How often the car was driven in a way that counts for the tests in general.</param>
/// <param name="ignitionCount">How often the engine was started.</param>
/// <param name="monitors">The counters of the single tests.</param>
public sealed class InUsePerformance(int conditionsCount, int ignitionCount, IReadOnlyList<MonitorPerformance> monitors)
{
    #region Properties & Fields

    /// <summary>
    /// Gets how often the car was driven in a way that counts for the tests in general.
    /// </summary>
    public int ConditionsCount { get; } = conditionsCount;

    /// <summary>
    /// Gets how often the engine was started.
    /// </summary>
    public int IgnitionCount { get; } = ignitionCount;

    /// <summary>
    /// Gets the counters of the single tests, in the order the car has sent them. Older cars don't report all of them.
    /// </summary>
    public IReadOnlyList<MonitorPerformance> Monitors { get; } = monitors;

    #endregion
}