using System;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace OBD.NET.Logging;

/// <summary>
/// Contains everything the library logs.
/// </summary>
/// <remarks>
/// Only <see cref="LogLevel.Trace"/> may contain data from the car, because this could be the VIN. Nothing is formatted if the level is turned off.
/// </remarks>
internal static partial class ObdLog
{
    #region Methods - Connection

    [LoggerMessage(1, LogLevel.Information, "Connecting to {Connection}.")]
    public static partial void Connecting(ILogger logger, string connection);

    [LoggerMessage(2, LogLevel.Information, "The adapter is connected to the car. The protocol is {Protocol}.")]
    public static partial void CarConnected(ILogger logger, ObdProtocol protocol);

    [LoggerMessage(3, LogLevel.Information, "Disconnected from {Connection}.")]
    public static partial void Disconnected(ILogger logger, string connection);

    [LoggerMessage(4, LogLevel.Warning, "Connecting to {Connection} failed.")]
    public static partial void ConnectingFailed(ILogger logger, string connection, Exception exception);

    [LoggerMessage(5, LogLevel.Error, "The connection to the adapter is lost.")]
    public static partial void ConnectionLost(ILogger logger, Exception exception);

    #endregion

    #region Methods - Timeouts and recovery

    [LoggerMessage(10, LogLevel.Warning, "The adapter has not answered the command '{Command}' within {ElapsedMilliseconds} ms.")]
    private static partial void CommandTimedOut(ILogger logger, string command, long elapsedMilliseconds);

    public static void CommandTimedOut(ILogger logger, ReadOnlySpan<byte> command, long elapsedMilliseconds)
    {
        if (logger.IsEnabled(LogLevel.Warning))
            CommandTimedOut(logger, Encoding.ASCII.GetString(command), elapsedMilliseconds);
    }

    [LoggerMessage(11, LogLevel.Debug, "The last command has no answer yet. Interrupting the adapter.")]
    public static partial void Interrupting(ILogger logger);

    [LoggerMessage(12, LogLevel.Warning, "The adapter has restarted. Setting it up again.")]
    public static partial void AdapterRestarted(ILogger logger);

    [LoggerMessage(13, LogLevel.Warning, "The adapter has lost the connection to the car. The next request connects it again.")]
    public static partial void CarLost(ILogger logger);

    #endregion

    #region Methods - Commands

    [LoggerMessage(20, LogLevel.Debug, "The adapter has answered the command '{Command}' after {ElapsedMilliseconds} ms.")]
    private static partial void CommandAnswered(ILogger logger, string command, long elapsedMilliseconds);

    public static void CommandAnswered(ILogger logger, ReadOnlySpan<byte> command, long elapsedMilliseconds)
    {
        if (logger.IsEnabled(LogLevel.Debug))
            CommandAnswered(logger, Encoding.ASCII.GetString(command), elapsedMilliseconds);
    }

    [LoggerMessage(21, LogLevel.Debug, "There is no usable answer to '{Name}': {Error}.")]
    public static partial void RequestFailed(ILogger logger, string name, ObdError error);

    [LoggerMessage(22, LogLevel.Debug, "Checking that the adapter is idle.")]
    public static partial void Synchronizing(ILogger logger);

    [LoggerMessage(23, LogLevel.Debug, "The answer to '{Name}' is not the usual one. Asking again to see if an ECU is missing.")]
    public static partial void AnswerCountChanged(ILogger logger, string name);

    [LoggerMessage(24, LogLevel.Debug, "The answer to '{Name}' contains no usable value for {Count} of the PIDs. Asking for them separately.")]
    public static partial void CombinedAnswerIncomplete(ILogger logger, string name, int count);

    [LoggerMessage(25, LogLevel.Information, "The ECU {Ecu:X} only answers requests to all ECUs. From now on its standard values are read this way.")]
    public static partial void OnlyAnswersAll(ILogger logger, uint ecu);

    #endregion

    #region Methods - Trouble codes

    [LoggerMessage(50, LogLevel.Information, "Clearing the trouble codes.")]
    public static partial void ClearingTroubleCodes(ILogger logger);

    [LoggerMessage(51, LogLevel.Information, "The car has cleared its trouble codes.")]
    public static partial void TroubleCodesCleared(ILogger logger);

    #endregion

    #region Methods - Monitoring

    [LoggerMessage(40, LogLevel.Error, "A handler of the event ObdMonitor.Updated has thrown an exception.")]
    public static partial void HandlerFailed(ILogger logger, Exception exception);

    [LoggerMessage(41, LogLevel.Warning, "The CAN bus has more messages than the adapter can pass on. Some are lost, so use filters.")]
    public static partial void MessagesLost(ILogger logger);

    #endregion

    #region Methods - Raw traffic

    [LoggerMessage(30, LogLevel.Trace, "Sent: {Data}")]
    private static partial void Sent(ILogger logger, string data);

    public static void Sent(ILogger logger, ReadOnlySpan<byte> data)
    {
        if (logger.IsEnabled(LogLevel.Trace))
            Sent(logger, Escape(data));
    }

    [LoggerMessage(31, LogLevel.Trace, "Received: {Data}")]
    private static partial void Received(ILogger logger, string data);

    public static void Received(ILogger logger, ReadOnlySpan<byte> data)
    {
        if (logger.IsEnabled(LogLevel.Trace))
            Received(logger, Escape(data));
    }

    // Keeps every byte visible and everything in one line.
    internal static string Escape(ReadOnlySpan<byte> data)
    {
        StringBuilder text = new(data.Length + 8);
        foreach (byte value in data)
            _ = value switch
            {
                (byte)'\r' => text.Append(@"\r"),
                (byte)'\n' => text.Append(@"\n"),
                (byte)'\\' => text.Append(@"\\"),
                >= (byte)' ' and <= (byte)'~' => text.Append((char)value),
                _ => text.Append(CultureInfo.InvariantCulture, $@"\x{value:X2}")
            };

        return text.ToString();
    }

    #endregion
}