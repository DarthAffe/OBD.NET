using System;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// A clock that only moves if the test wants it to.
/// </summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    #region Properties & Fields

    public TimeSpan Elapsed { get; set; }
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    #endregion

    #region Methods

    public override long GetTimestamp() => Elapsed.Ticks;

    #endregion
}