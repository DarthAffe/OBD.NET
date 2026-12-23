using System.Threading;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// Behaves like the UI thread of an app that is blocked: whatever is posted to it never runs.
/// </summary>
internal sealed class BlockedSynchronizationContext : SynchronizationContext
{
    #region Properties & Fields

    private int _postCount;

    public int PostCount => _postCount;

    #endregion

    #region Methods

    public override void Post(SendOrPostCallback d, object? state) => Interlocked.Increment(ref _postCount);

    public override void Send(SendOrPostCallback d, object? state) => Interlocked.Increment(ref _postCount);

    #endregion
}