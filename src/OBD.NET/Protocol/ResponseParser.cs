using System;
using System.Buffers;
using System.Collections.Generic;

namespace OBD.NET.Protocol;

/// <summary>
/// Reads the text the adapter has sent as answer to an OBD request. The headers have to be turned on.
/// </summary>
internal static class ResponseParser
{
    #region Constants

    private static readonly SearchValues<byte> FrameCharacters = SearchValues.Create("0123456789ABCDEFabcdef "u8);

    #endregion

    #region Methods

    /// <summary>
    /// Reads the answer of a car that uses CAN. This never fails, problems are part of the result.
    /// </summary>
    /// <param name="answer">The text up to the prompt, without the echo of the command.</param>
    /// <returns>The messages and the problems that were found.</returns>
    public static ObdResponse ParseCan(ReadOnlyMemory<byte> answer)
    {
        List<EcuMessage> messages = [];
        return Parse(answer, messages, new CanMessageAssembler(messages));
    }

    /// <summary>
    /// Reads the answer of a car that uses SAE J1850 (PWM or VPW). This never fails, problems are part of the result.
    /// </summary>
    /// <param name="answer">The text up to the prompt, without the echo of the command.</param>
    /// <returns>The messages and the problems that were found.</returns>
    public static ObdResponse ParseJ1850(ReadOnlyMemory<byte> answer)
    {
        List<EcuMessage> messages = [];
        return Parse(answer, messages, new SerialMessageAssembler(messages, true));
    }

    /// <summary>
    /// Reads the answer of a car that uses the K line (ISO 9141-2 or ISO 14230-4, also known as KWP2000). This never fails, problems are part of the result.
    /// </summary>
    /// <param name="answer">The text up to the prompt, without the echo of the command.</param>
    /// <returns>The messages and the problems that were found.</returns>
    public static ObdResponse ParseKLine(ReadOnlyMemory<byte> answer)
    {
        List<EcuMessage> messages = [];
        return Parse(answer, messages, new SerialMessageAssembler(messages, false));
    }

    private static ObdResponse Parse(ReadOnlyMemory<byte> answer, List<EcuMessage> messages, IMessageAssembler assembler)
    {
        ObdError? error = null;
        int lineCount = 0;

        ReadOnlySpan<byte> remaining = answer.Span;
        while (!remaining.IsEmpty)
        {
            int end = remaining.IndexOfAny((byte)'\r', (byte)'\n');
            ReadOnlySpan<byte> line = RemoveProgress(end < 0 ? remaining : remaining[..end]);
            remaining = end < 0 ? default : remaining[(end + 1)..];

            if (line.IsEmpty)
                continue;

            ObdError? lineError;
            if (line.ContainsAnyExcept(FrameCharacters))
                lineError = GetError(line);
            else
            {
                lineError = assembler.TryAdd(line) ? null : ObdError.DataError;
                lineCount++;
            }

            // The first problem is usually the cause of the others, but after a restart the adapter has to be set up again.
            if (lineError == ObdError.AdapterReset)
                error = lineError;
            else
                error ??= lineError;
        }

        if (!assembler.TryComplete())
            error ??= ObdError.DataError;

        RemovePendingResponses(messages);
        return new ObdResponse(messages, error, lineCount, answer);
    }

    // The adapter shows this while it tries the protocols or wakes up the bus. The answer can follow in the same line.
    private static ReadOnlySpan<byte> RemoveProgress(ReadOnlySpan<byte> line)
    {
        line = line.Trim((byte)' ');
        if (line.StartsWith("SEARCHING"u8))
            line = line["SEARCHING".Length..].TrimStart(". "u8);

        if (!line.StartsWith("BUS INIT"u8))
            return line;

        ReadOnlySpan<byte> result = line["BUS INIT".Length..].TrimStart(":. "u8);
        if (result.StartsWith("OK"u8))
            return result["OK".Length..].TrimStart((byte)' ');

        // The text is needed to tell what has failed.
        return result.StartsWith("ERROR"u8) ? line : result;
    }

    // Uses Contains, because some messages can have a prefix or follow the damaged data they belong to.
    internal static ObdError? GetError(ReadOnlySpan<byte> line)
    {
        if (Contains(line, "LV RESET"u8) || Contains(line, "ELM327"u8) || Contains(line, "ERR94"u8))
            return ObdError.AdapterReset;

        if (Contains(line, "NO DATA"u8))
            return ObdError.NoData;

        if (Contains(line, "UNABLE TO CONNECT"u8) || Contains(line, "BUS INIT"u8))
            return ObdError.UnableToConnect;

        if (Contains(line, "DATA ERROR"u8) || Contains(line, "RX ERROR"u8))
            return ObdError.DataError;

        if (Contains(line, "CAN ERROR"u8) || Contains(line, "BUS ERROR"u8) || Contains(line, "BUS BUSY"u8) || Contains(line, "FB ERROR"u8))
            return ObdError.BusError;

        if (Contains(line, "BUFFER FULL"u8))
            return ObdError.BufferFull;

        if (Contains(line, "STOPPED"u8))
            return ObdError.Interrupted;

        // Only a warning that the adapter goes to sleep soon.
        if (Contains(line, "ACT ALERT"u8) || Contains(line, "LP ALERT"u8))
            return null;

        if (line.SequenceEqual("?"u8))
            return ObdError.UnknownCommand;

        if ((line.Length == 5) && line.StartsWith("ERR"u8) && char.IsAsciiHexDigit((char)line[3]) && char.IsAsciiHexDigit((char)line[4]))
            return ObdError.AdapterFailure;

        return ObdError.UnexpectedResponse;
    }

    private static bool Contains(ReadOnlySpan<byte> line, ReadOnlySpan<byte> text) => line.IndexOf(text) >= 0;

    // An ECU that needs more time says so and sends the real answer later. If that never comes, the message stays and tells the reason.
    private static void RemovePendingResponses(List<EcuMessage> messages)
    {
        for (int i = messages.Count - 2; i >= 0; i--)
        {
            EcuMessage message = messages[i];
            if (message.Data.Span is [ObdResponse.NegativeResponse, _, ObdResponse.ResponsePending] && (messages.FindIndex(i + 1, x => x.Ecu == message.Ecu) >= 0))
                messages.RemoveAt(i);
        }
    }

    #endregion
}