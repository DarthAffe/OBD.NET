using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using OBD.NET.Commands;

namespace OBD.NET.Protocol;

/// <summary>
/// Everything the adapter has sent as answer to one request.
/// </summary>
/// <param name="messages">The complete messages, in the order they were finished.</param>
/// <param name="error">The problem that was found, or <c>null</c>. There can still be messages, for example if only the answer of one ECU was damaged.</param>
/// <param name="lineCount">The number of lines with data.</param>
/// <param name="text">The unchanged text of the adapter.</param>
internal sealed class ObdResponse(IReadOnlyList<EcuMessage> messages, ObdError? error, int lineCount, ReadOnlyMemory<byte> text)
{
    #region Constants

    public const byte NegativeResponse = 0x7F;
    public const byte ResponsePending = 0x78;

    private const byte ServiceNotSupported = 0x11;
    private const byte FunctionNotSupported = 0x12;

    private const byte PositiveResponseOffset = 0x40;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the complete messages, in the order they were finished.
    /// </summary>
    public IReadOnlyList<EcuMessage> Messages { get; } = messages;

    /// <summary>
    /// Gets the problem that was found, or <c>null</c>. There can still be messages, for example if only the answer of one ECU was damaged.
    /// </summary>
    public ObdError? Error { get; } = error;

    /// <summary>
    /// Gets the number of lines with data. A long message has several.
    /// </summary>
    public int LineCount { get; } = lineCount;

    #endregion

    #region Methods

    /// <summary>
    /// Returns the messages that answer a request, without the repeated service and parameters.
    /// </summary>
    /// <param name="service">The requested service.</param>
    /// <param name="parameters">The bytes that were sent after the service.</param>
    /// <returns>At least one message. With older protocols, an ECU can send several, for example if it has more than three trouble codes. Check <see cref="Error"/> if it matters that no ECU is missing.</returns>
    /// <exception cref="ObdException">There is no answer to the request.</exception>
    public IReadOnlyList<EcuMessage> GetAnswers(byte service, ReadOnlySpan<byte> parameters)
    {
        List<EcuMessage> answers = [];
        EcuMessage? rejection = null;

        foreach (EcuMessage message in Messages)
        {
            ReadOnlySpan<byte> data = message.Data.Span;
            if ((data[0] == service + PositiveResponseOffset) && data[1..].StartsWith(parameters))
                answers.Add(message with { Data = message.Data[(1 + parameters.Length)..] });
            else if (IsRejection(data, service))
                rejection ??= message;
        }

        if (answers.Count > 0)
            return answers;

        if (Error is ObdError error)
            throw CreateException(error, GetDescription(error));

        if (rejection is EcuMessage rejected)
            throw CreateRejectedException(rejected);

        throw CreateException(ObdError.UnexpectedResponse, GetDescription(ObdError.UnexpectedResponse));
    }

    /// <summary>
    /// Returns the messages that answer a request, but only if no ECU is missing.
    /// </summary>
    /// <param name="service">The requested service.</param>
    /// <param name="parameters">The bytes that were sent after the service.</param>
    /// <returns>At least one message.</returns>
    /// <exception cref="ObdException">There is no answer to the request, or at least one ECU has not answered properly.</exception>
    public IReadOnlyList<EcuMessage> GetCompleteAnswers(byte service, ReadOnlySpan<byte> parameters)
    {
        if (Error is ObdError error)
            throw CreateException(error, GetDescription(error));

        IReadOnlyList<EcuMessage> answers = GetAnswers(service, parameters);

        // An ECU without the service has nothing to tell. All other reasons mean that something is missing.
        foreach (EcuMessage message in Messages)
            if (IsRejection(message.Data.Span, service) && (message.Data.Span[^1] is not (ServiceNotSupported or FunctionNotSupported)) && !HasAnswer(answers, message.Ecu))
                throw CreateRejectedException(message);

        return answers;
    }

    /// <summary>
    /// Returns the response without the messages of other ECUs.
    /// </summary>
    /// <param name="ecu">The ECU that was asked.</param>
    /// <returns>The response with the remaining messages.</returns>
    public ObdResponse KeepOnly(uint ecu)
    {
        foreach (EcuMessage message in Messages)
            if (message.Ecu != ecu)
                return new ObdResponse([.. Messages.Where(x => x.Ecu == ecu)], Error, LineCount, text);

        return this;
    }

    /// <summary>
    /// Checks if a message starts like an answer to a request for one or several PIDs.
    /// </summary>
    /// <param name="message">The data of the message.</param>
    /// <param name="command">The request.</param>
    /// <returns><c>true</c> if the first PID of the message was requested.</returns>
    public static bool IsPidAnswer(ReadOnlySpan<byte> message, ObdCommand command)
        => (message.Length >= 2) && (message[0] == command.Service + PositiveResponseOffset) && command.Parameters.Contains(message[1]);

    /// <summary>
    /// Checks if there is at least one message with the value of a requested PID.
    /// </summary>
    /// <param name="command">The request.</param>
    /// <returns><c>true</c> if there is one.</returns>
    public bool HasPidAnswer(ObdCommand command)
    {
        foreach (EcuMessage message in Messages)
            if (IsPidAnswer(message.Data.Span, command))
                return true;

        return false;
    }

    /// <summary>
    /// Checks if nobody has answered, or only to reject the request.
    /// </summary>
    /// <param name="service">The requested service.</param>
    /// <returns><c>false</c> if there is an answer or another problem.</returns>
    public bool IsUnanswered(byte service)
    {
        foreach (EcuMessage message in Messages)
            if (!IsRejection(message.Data.Span, service))
                return false;

        return Error is null or ObdError.NoData;
    }

    private static bool IsRejection(ReadOnlySpan<byte> data, byte service) => (data.Length >= 3) && (data[0] == NegativeResponse) && (data[1] == service);

    private static bool HasAnswer(IReadOnlyList<EcuMessage> answers, uint ecu)
    {
        foreach (EcuMessage answer in answers)
            if (answer.Ecu == ecu)
                return true;

        return false;
    }

    // J1850 repeats the request before the code, so the code is always the last byte.
    private ObdException CreateRejectedException(EcuMessage message)
        => CreateException(ObdError.Rejected, message.Data.Span[^1] == ResponsePending ? $"The ECU {message.Ecu:X} has asked for more time, but never answered the request."
                                                                                       : $"The ECU {message.Ecu:X} has rejected the request with the code 0x{message.Data.Span[^1]:X2}.");

    private ObdException CreateException(ObdError error, string message) => new(error, message, text.IsEmpty ? null : Encoding.Latin1.GetString(text.Span));

    private static string GetDescription(ObdError error) => error switch
    {
        ObdError.NoData => "The car has not answered.",
        ObdError.UnableToConnect => "The adapter could not connect to the car. Check if the ignition is on.",
        ObdError.BusError => "The adapter could not use the bus of the car.",
        ObdError.DataError => "The answer of the car was damaged or incomplete.",
        ObdError.BufferFull => "The car has sent more data than the adapter could pass on.",
        ObdError.Interrupted => "The adapter was interrupted before the car has answered.",
        ObdError.UnknownCommand => "The adapter does not know the command.",
        ObdError.AdapterReset => "The adapter has restarted.",
        ObdError.AdapterFailure => "The adapter has reported an internal error.",
        _ => "The answer does not belong to the request."
    };

    #endregion
}