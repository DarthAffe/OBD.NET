namespace OBD.NET.Values;

/// <summary>
/// Tells how often a single test was able to do its work. Both numbers are 0 if the car doesn't have the part.
/// </summary>
/// <param name="Monitor">The test.</param>
/// <param name="CompletionCount">How often the test has run long enough to find a malfunction.</param>
/// <param name="ConditionsCount">How often the car was used in a way that should have allowed the test to run.</param>
public readonly record struct MonitorPerformance(PerformanceMonitor Monitor, int CompletionCount, int ConditionsCount)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the <see cref="CompletionCount"/> divided by the <see cref="ConditionsCount"/>, or <c>null</c> if the conditions were never met. It can be greater than 1.
    /// </summary>
    public double? Ratio => ConditionsCount == 0 ? null : (double)CompletionCount / ConditionsCount;

    #endregion
}