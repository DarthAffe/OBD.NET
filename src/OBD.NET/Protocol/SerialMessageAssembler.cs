using System;
using System.Buffers;
using System.Collections.Generic;

namespace OBD.NET.Protocol;

/// <summary>
/// Reads the messages of the protocols that are older than CAN: SAE J1850, ISO 9141-2 and ISO 14230-4 (KWP2000).
/// Each line is a message with a header and a checksum. Long answers are sent as several numbered messages, which are joined.
/// </summary>
/// <param name="messages">The list complete messages are added to.</param>
/// <param name="isJ1850"><c>true</c> for SAE J1850, <c>false</c> for ISO 9141-2 and ISO 14230-4.</param>
internal sealed class SerialMessageAssembler(List<EcuMessage> messages, bool isJ1850) : IMessageAssembler
{
    #region Constants

    private const int HeaderLength = 3;
    private const int ChecksumLength = 1;

    // J1850 allows 12 bytes, ISO 9141-2 one less.
    private const int MaximumLengthWithoutLengthField = 12;
    private const int MaximumLength = HeaderLength + 1 + byte.MaxValue + ChecksumLength;

    private const byte VehicleInformationResponse = 0x49;
    private const int NumberedMessageLength = 7;
    private const int NumberedMessagePrefixLength = 3;
    private const int NumberedMessageDataLength = NumberedMessageLength - NumberedMessagePrefixLength;

    #endregion

    #region Properties & Fields

    private readonly List<PartialMessage> _partialMessages = [];

    #endregion

    #region Methods

    /// <inheritdoc />
    public bool TryAdd(ReadOnlySpan<byte> line)
    {
        Span<byte> digits = stackalloc byte[2 * MaximumLength];
        int count = 0;
        foreach (byte character in line)
        {
            if (character == ' ')
                continue;

            if (count == digits.Length)
                return false;

            digits[count++] = character;
        }

        Span<byte> bytes = stackalloc byte[MaximumLength];
        if (Convert.FromHexString(digits[..count], bytes, out _, out int length) != OperationStatus.Done)
            return false;

        bytes = bytes[..length];
        if ((length <= HeaderLength + ChecksumLength) || (bytes[^1] != GetChecksum(bytes[..^1])))
            return false;

        int headerLength = GetHeaderLength(bytes);
        if (headerLength == 0)
            return false;

        return TryAdd(bytes[2], bytes[headerLength..^ChecksumLength]);
    }

    /// <inheritdoc />
    public bool TryComplete()
    {
        bool isComplete = true;
        foreach (PartialMessage message in _partialMessages)
        {
            if (message.TryJoin(out byte[] data))
                messages.Add(new EcuMessage(message.Ecu, data));
            else
                isComplete = false;
        }

        _partialMessages.Clear();
        return isComplete;
    }

    // The header always contains the receiver and the sender in the second and third byte. Returns 0 if it is not valid.
    private int GetHeaderLength(ReadOnlySpan<byte> bytes)
    {
        // The upper two bits tell the kind of header: 01 is used by ISO 9141-2, 10 and 11 by ISO 14230-4. With 00 there are no addresses, which isn't allowed for OBD.
        int kind = bytes[0] >> 6;
        if (isJ1850 || (kind == 0b01))
            return bytes.Length <= MaximumLengthWithoutLengthField ? HeaderLength : 0;

        if (kind == 0b00)
            return 0;

        // The length is part of the first byte. If it is 0, there is an additional byte for it.
        int length = bytes[0] & 0x3F;
        int headerLength = HeaderLength;
        if (length == 0)
            length = bytes[headerLength++];

        return (length > 0) && (bytes.Length == headerLength + length + ChecksumLength) ? headerLength : 0;
    }

    private bool TryAdd(byte ecu, ReadOnlySpan<byte> data)
    {
        // Only vehicle information (service 09) uses numbers. The messages that tell how many will follow are shorter and have none.
        if ((data.Length != NumberedMessageLength) || (data[0] != VehicleInformationResponse))
        {
            messages.Add(new EcuMessage(ecu, data.ToArray()));
            return true;
        }

        byte type = data[1];
        PartialMessage? message = _partialMessages.Find(x => (x.Ecu == ecu) && (x.Type == type));
        if (message == null)
        {
            message = new PartialMessage(ecu, type);
            _partialMessages.Add(message);
        }

        return message.TryAdd(data[2], data[NumberedMessagePrefixLength..]);
    }

    private byte GetChecksum(ReadOnlySpan<byte> bytes)
    {
        if (!isJ1850)
        {
            byte sum = 0;
            foreach (byte value in bytes)
                sum = unchecked((byte)(sum + value));

            return sum;
        }

        // CRC-8 with the polynomial 0x1D.
        int crc = 0xFF;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++)
                crc = (crc & 0x80) != 0 ? ((crc << 1) ^ 0x1D) & 0xFF : crc << 1;
        }

        return (byte)(crc ^ 0xFF);
    }

    #endregion

    #region Classes

    private sealed class PartialMessage(byte ecu, byte type)
    {
        #region Properties & Fields

        // The key is the number of the message, which starts with 1.
        private readonly SortedList<byte, byte[]> _parts = [];

        public byte Ecu { get; } = ecu;
        public byte Type { get; } = type;

        #endregion

        #region Methods

        public bool TryAdd(byte number, ReadOnlySpan<byte> data)
        {
            // An ECU can repeat a message if it thinks that it got lost.
            if (_parts.TryGetValue(number, out byte[]? existing))
                return data.SequenceEqual(existing);

            _parts.Add(number, data.ToArray());
            return true;
        }

        public bool TryJoin(out byte[] data)
        {
            data = [];

            // The numbers are sorted and unique, so nothing is missing in between if the first and the last one fit.
            if ((_parts.GetKeyAtIndex(0) != 1) || (_parts.GetKeyAtIndex(_parts.Count - 1) != _parts.Count))
                return false;

            data = [VehicleInformationResponse, Type, .. new byte[_parts.Count * NumberedMessageDataLength]];
            for (int i = 0; i < _parts.Count; i++)
                _parts.GetValueAtIndex(i).CopyTo(data, 2 + (i * NumberedMessageDataLength));

            return true;
        }

        #endregion
    }

    #endregion
}