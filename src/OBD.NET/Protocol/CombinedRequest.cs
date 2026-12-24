using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using OBD.NET.Commands;

namespace OBD.NET.Protocol;

/// <summary>
/// Asks for several PIDs at once, which only works with CAN. Each ECU answers with a single message that contains all PIDs it knows, in any order.
/// </summary>
internal sealed class CombinedRequest
{
    #region Constants

    /// <summary>
    /// The number of PIDs that fit into a request.
    /// </summary>
    public const int MaximumCount = 6;

    #endregion

    #region Properties & Fields

    private readonly IReadOnlyDictionary<byte, int> _lengths;

    /// <summary>
    /// Gets the command to send.
    /// </summary>
    public ObdCommand Command { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Creates a request.
    /// </summary>
    /// <param name="lengths">The numbers of the PIDs, and how many data bytes each of them has. Without the exact length, nobody knows where the next one starts.</param>
    /// <param name="target">The ECU to ask, or <c>null</c> for all of them.</param>
    public CombinedRequest(IReadOnlyDictionary<byte, int> lengths, EcuAddress? target = null)
    {
        byte[] ids = [.. lengths.Keys.Order()];

        this._lengths = lengths;
        this.Command = new ObdCommand<object?>(Pid.LiveDataService, ids, $"PIDs {Convert.ToHexString(ids)}", null, _ => null, target);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the values out of an answer. Messages that don't fit exactly are not used at all, because it isn't known which part of them is wrong.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="values">The values by the number of the PID are added to this. If there are several, the ECU with the lowest address is used.</param>
    /// <returns><c>false</c> if there was a message that doesn't fit.</returns>
    public bool TryRead(ObdResponse response, Dictionary<byte, EcuMessage> values)
    {
        bool result = true;
        foreach (EcuMessage message in response.Messages)
        {
            if (message.Data.Span is [ObdResponse.NegativeResponse, Pid.LiveDataService, ..])
                continue;

            if (!TryRead(message, out Dictionary<byte, EcuMessage>? messageValues))
            {
                result = false;
                continue;
            }

            foreach ((byte id, EcuMessage value) in messageValues)
                if (!values.TryGetValue(id, out EcuMessage existing) || (value.Ecu < existing.Ecu))
                    values[id] = value;
        }

        return result;
    }

    private bool TryRead(EcuMessage message, [NotNullWhen(true)] out Dictionary<byte, EcuMessage>? values)
    {
        values = null;
        if (!ObdResponse.IsPidAnswer(message.Data.Span, Command))
            return false;

        Dictionary<byte, EcuMessage> result = [];
        ReadOnlyMemory<byte> remaining = message.Data[1..];
        while (!remaining.IsEmpty)
        {
            byte id = remaining.Span[0];
            if (!_lengths.TryGetValue(id, out int length) || (remaining.Length <= length) || !result.TryAdd(id, message with { Data = remaining.Slice(1, length) }))
                return false;

            remaining = remaining[(1 + length)..];
        }

        values = result;
        return true;
    }

    #endregion
}