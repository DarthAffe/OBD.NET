using System;

namespace OBD.NET.Protocol;

/// <summary>
/// Tells when to read the monitored values again.
/// </summary>
/// <param name="interval">The time from the start of one round to the start of the next one.</param>
/// <param name="time">The clock.</param>
internal sealed class MonitorSchedule(TimeSpan interval, TimeProvider time)
{
    #region Constants

    // Some problems are reported immediately, and PIDs the car doesn't support aren't even asked for. Without a break this would keep the processor busy for nothing.
    private static readonly TimeSpan MinimumIntervalWithoutValues = TimeSpan.FromSeconds(1);

    #endregion

    #region Properties & Fields

    private readonly long _start = time.GetTimestamp();
    private TimeSpan _due;

    #endregion

    #region Methods

    /// <summary>
    /// Returns how long to wait before the next round. Call this once after each round.
    /// </summary>
    /// <param name="hasValues">Tells if the last round has returned at least one value.</param>
    public TimeSpan GetDelay(bool hasValues)
    {
        _due += hasValues || (interval > MinimumIntervalWithoutValues) ? interval : MinimumIntervalWithoutValues;

        // Rounds that were missed are left out.
        TimeSpan now = time.GetElapsedTime(_start);
        if (_due < now)
            _due = now;

        return _due - now;
    }

    #endregion
}