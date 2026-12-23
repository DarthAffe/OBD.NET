namespace OBD.NET;

/// <summary>
/// Tells why a request has failed.
/// </summary>
public enum ObdError
{
    /// <summary>
    /// The connection to the adapter is lost. Connect again to continue.
    /// </summary>
    ConnectionLost,

    /// <summary>
    /// The adapter has not answered in time. The connection can still be used, and the next request tries to reach the adapter again.
    /// </summary>
    Timeout
}