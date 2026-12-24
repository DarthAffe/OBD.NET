namespace OBD.NET.Logging;

/// <summary>
/// Tells what the client recovers from. The names are part of the metrics.
/// </summary>
internal enum RecoveryReason
{
    /// <summary>
    /// The last request has timed out or was cancelled, so the adapter has to be interrupted first.
    /// </summary>
    AnswerMissing,

    /// <summary>
    /// The adapter has restarted and has to be set up again.
    /// </summary>
    AdapterRestarted,

    /// <summary>
    /// The adapter has lost the car and has to connect to it again.
    /// </summary>
    CarLost,

    /// <summary>
    /// The CAN bus had more messages than the adapter could pass on, so it has to start listening again.
    /// </summary>
    MessagesLost
}