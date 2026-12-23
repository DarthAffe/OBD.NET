using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace OBD.NET.Logging;

/// <summary>
/// Contains everything the library measures. The figures are described at <see cref="ObdClient.MeterName"/>.
/// </summary>
/// <remarks>
/// The listeners are called by the thread that measures. Their exceptions are ignored, because otherwise they would look like a failed query.
/// </remarks>
internal sealed class ObdMetrics
{
    #region Constants

    private const string OperationTag = "obd.operation.name";
    private const string ErrorTag = "error.type";
    private const string ReasonTag = "obd.recovery.reason";

    // The usual limits are made for milliseconds. A request takes between 10 ms and 200 ms, and connecting up to 30 s.
    private static readonly double[] DurationLimits = [0.01, 0.02, 0.03, 0.05, 0.075, 0.1, 0.15, 0.2, 0.3, 0.5, 1, 2, 5, 10, 30];

    #endregion

    #region Properties & Fields

    private readonly Counter<long> _operations;
    private readonly Histogram<double> _duration;
    private readonly Counter<long> _recoveries;

    /// <summary>
    /// Gets the metrics all clients share.
    /// </summary>
    public static ObdMetrics Default { get; } = new(new Meter(ObdClient.MeterName));

    /// <summary>
    /// Gets a value indicating whether anybody is interested in operations.
    /// </summary>
    public bool IsEnabled => _operations.Enabled || _duration.Enabled;

    #endregion

    #region Constructors

    public ObdMetrics(Meter meter)
    {
        this._operations = meter.CreateCounter<long>("obd.client.operations", "{operation}", "The number of completed operations, for example queries.");
        this._duration = meter.CreateHistogram("obd.client.operation.duration", "s", "How long the operations took, including the time they waited for others.", null,
                                               new InstrumentAdvice<double> { HistogramBucketBoundaries = DurationLimits });
        this._recoveries = meter.CreateCounter<long>("obd.client.recoveries", "{recovery}", "The number of problems the client has dealt with itself.");
    }

    #endregion

    #region Methods

    /// <summary>
    /// Adds a completed operation.
    /// </summary>
    /// <param name="name">The name of the method the app has called, without Async.</param>
    /// <param name="start">The timestamp of its start.</param>
    /// <param name="exception">The reason if it has failed.</param>
    public void AddOperation(string name, long start, Exception? exception = null)
    {
        if (!IsEnabled)
            return;

        TagList tags = new() { { OperationTag, name } };
        if (exception != null)
            tags.Add(ErrorTag, exception is ObdException error ? Enum.GetName(error.Error) : exception.GetType().FullName);

        double seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
        try
        {
            _operations.Add(1, tags);
            _duration.Record(seconds, tags);
        }
        catch
        {
            // See the remarks.
        }
    }

    /// <summary>
    /// Adds a problem the client deals with itself.
    /// </summary>
    public void AddRecovery(RecoveryReason reason)
    {
        try
        {
            _recoveries.Add(1, new KeyValuePair<string, object?>(ReasonTag, Enum.GetName(reason)));
        }
        catch
        {
            // See the remarks.
        }
    }

    #endregion
}