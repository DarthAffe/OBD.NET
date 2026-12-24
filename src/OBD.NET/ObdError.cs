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
    Timeout,

    /// <summary>
    /// The car has not answered (<c>NO DATA</c>). Usually it doesn't support the request, but it could also be busy.
    /// This is also used if the protocol of the car can't reach the ECU a command is meant for.
    /// </summary>
    NoData,

    /// <summary>
    /// An ECU has received the request, but refuses to answer it.
    /// </summary>
    Rejected,

    /// <summary>
    /// The adapter could not find a protocol the car understands, or could not wake up its bus (<c>UNABLE TO CONNECT</c> or <c>BUS INIT: ...ERROR</c>).
    /// Often the ignition is off.
    /// </summary>
    UnableToConnect,

    /// <summary>
    /// The adapter could not use the bus of the car, for example because of a wrong protocol or a problem with the wiring
    /// (<c>CAN ERROR</c>, <c>BUS ERROR</c>, <c>BUS BUSY</c> or <c>FB ERROR</c>).
    /// </summary>
    BusError,

    /// <summary>
    /// The answer was damaged or incomplete. It is worth trying again.
    /// </summary>
    DataError,

    /// <summary>
    /// The car has sent data faster than the adapter could pass it on (<c>BUFFER FULL</c>).
    /// </summary>
    BufferFull,

    /// <summary>
    /// The adapter was interrupted before the car has answered (<c>STOPPED</c>).
    /// </summary>
    Interrupted,

    /// <summary>
    /// The adapter does not know the command (<c>?</c>).
    /// </summary>
    UnknownCommand,

    /// <summary>
    /// The adapter has restarted and lost its settings, for example because its supply voltage was too low (<c>LV RESET</c>).
    /// </summary>
    AdapterReset,

    /// <summary>
    /// The adapter has reported an internal error (<c>ERR</c> and a number).
    /// </summary>
    AdapterFailure,

    /// <summary>
    /// The answer doesn't belong to the request or can't be understood.
    /// </summary>
    UnexpectedResponse,

    /// <summary>
    /// The adapter is used by <see cref="ObdClient.MonitorCan"/> and can't handle other requests until this has ended.
    /// </summary>
    AdapterBusy
}