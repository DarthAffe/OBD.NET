using System;
using System.Collections.Generic;
using OBD.NET.Commands;

namespace OBD.NET.Protocol;

/// <summary>
/// Remembers how many lines the car answers a request with.
/// </summary>
/// <remarks>
/// The adapter normally waits up to 200 ms to see if another ECU answers. If it knows how many lines to expect, it returns right after the last one.
/// A number that is too small would hide an ECU, so it is only used after the car has answered the same way several times, and it is checked again regularly.
/// The regular check isn't needed if only a single ECU is asked, because there is no other one to hide. A longer answer of the same ECU is noticed without it, because its end is missing.
/// </remarks>
/// <param name="timeProvider">The clock.</param>
internal sealed class AnswerCounter(TimeProvider timeProvider)
{
    #region Constants

    // The adapter takes a single hexadecimal digit.
    private const int MaximumLineCount = 0xF;

    private const int RequiredConfirmations = 2;
    private const int MaximumEntries = 0x200;

    private static readonly TimeSpan ValidTime = TimeSpan.FromSeconds(10);

    #endregion

    #region Properties & Fields

    private readonly Dictionary<(byte Service, uint Ecu, ulong Parameters), Entry> _entries = [];

    #endregion

    #region Methods

    /// <summary>
    /// Returns how many lines the car will answer with, or <c>null</c> if this is not certain.
    /// </summary>
    /// <param name="command">A request with up to six parameters.</param>
    public int? GetExpectedLineCount(ObdCommand command)
        => _entries.TryGetValue(GetKey(command), out Entry? entry)
        && (entry.Confirmations >= RequiredConfirmations)
        && (entry.LineCount <= MaximumLineCount)
        && ((command.Target != null) || (timeProvider.GetElapsedTime(entry.Timestamp) < ValidTime)) ? entry.LineCount : null;

    /// <summary>
    /// Remembers an answer the adapter has waited for as long as possible.
    /// </summary>
    /// <param name="command">The request.</param>
    /// <param name="response">The answer.</param>
    public void Learn(ObdCommand command, ObdResponse response)
    {
        (byte, uint, ulong) key = GetKey(command);
        if (!IsComplete(command, response))
        {
            _entries.Remove(key);
            return;
        }

        if (!_entries.TryGetValue(key, out Entry? entry) || !entry.IsMatch(response))
        {
            // Only happens if an app always asks for something else.
            if (_entries.Count >= MaximumEntries)
                _entries.Clear();

            _entries[key] = entry = new Entry(response);
        }

        entry.Confirmations++;
        entry.Timestamp = timeProvider.GetTimestamp();
    }

    /// <summary>
    /// Checks if the same ECUs have answered as before, and forgets the number of lines if anything has changed.
    /// </summary>
    /// <param name="command">The request.</param>
    /// <param name="response">The answer to the request with the expected number of lines.</param>
    /// <returns><c>false</c> if something could be missing.</returns>
    public bool Check(ObdCommand command, ObdResponse response)
    {
        (byte, uint, ulong) key = GetKey(command);
        if (!_entries.TryGetValue(key, out Entry? entry))
            return false;

        bool isComplete = IsComplete(command, response) && entry.HasSameEcus(response);
        if (!isComplete || (response.LineCount != entry.LineCount))
            _entries.Remove(key);

        return isComplete;
    }

    /// <summary>
    /// Forgets everything.
    /// </summary>
    public void Clear() => _entries.Clear();

    private static bool IsComplete(ObdCommand command, ObdResponse response)
    {
        if ((response.Error != null) || (response.Messages.Count == 0))
            return false;

        foreach (EcuMessage message in response.Messages)
            if (!ObdResponse.IsPidAnswer(message.Data.Span, command))
                return false;

        return true;
    }

    private static (byte, uint, ulong) GetKey(ObdCommand command)
    {
        // The first digit is there because the PID 00 would not be visible otherwise.
        ulong parameters = 1;
        foreach (byte id in command.Parameters)
            parameters = (parameters << 8) | id;

        return (command.Service, command.Target?.RequestId ?? 0, parameters);
    }

    #endregion

    #region Classes

    private sealed class Entry
    {
        #region Properties & Fields

        private readonly uint[] _ecus;

        public int LineCount { get; }
        public int Confirmations { get; set; }
        public long Timestamp { get; set; }

        #endregion

        #region Constructors

        public Entry(ObdResponse response)
        {
            this.LineCount = response.LineCount;
            this._ecus = new uint[response.Messages.Count];
            for (int i = 0; i < _ecus.Length; i++)
                _ecus[i] = response.Messages[i].Ecu;
        }

        #endregion

        #region Methods

        public bool IsMatch(ObdResponse response) => (response.LineCount == LineCount) && HasSameEcus(response);

        // The order can differ each time.
        public bool HasSameEcus(ObdResponse response)
        {
            if (response.Messages.Count != _ecus.Length)
                return false;

            foreach (EcuMessage message in response.Messages)
                if (!_ecus.AsSpan().Contains(message.Ecu))
                    return false;

            return true;
        }

        #endregion
    }

    #endregion
}