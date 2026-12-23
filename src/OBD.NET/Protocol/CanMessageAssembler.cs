using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace OBD.NET.Protocol;

/// <summary>
/// Joins CAN frames to messages, as defined by ISO 15765-2. Frames of several ECUs can be mixed.
/// </summary>
/// <param name="messages">The list complete messages are added to.</param>
internal sealed class CanMessageAssembler(List<EcuMessage> messages)
{
    #region Constants

    private const int StandardIdDigits = 3;
    private const int ExtendedIdDigits = 8;
    private const int MaximumDataLength = 8;
    private const int MaximumDigits = ExtendedIdDigits + (2 * MaximumDataLength);

    private const uint MaximumStandardId = 0x7FF;
    private const uint MaximumExtendedId = 0x1FFFFFFF;

    #endregion

    #region Properties & Fields

    private readonly List<PartialMessage> _partialMessages = [];

    /// <summary>
    /// Gets a value indicating whether there are messages with missing frames.
    /// </summary>
    public bool HasPartialMessages => _partialMessages.Count > 0;

    #endregion

    #region Methods

    /// <summary>
    /// Adds a frame.
    /// </summary>
    /// <param name="line">The hexadecimal digits of the ID and the data, with or without spaces.</param>
    /// <returns><c>false</c> if the frame is damaged, or if it shows that an earlier one is missing.</returns>
    public bool TryAdd(ReadOnlySpan<byte> line)
    {
        Span<byte> digits = stackalloc byte[MaximumDigits];
        int count = 0;
        foreach (byte character in line)
        {
            if (character == ' ')
                continue;

            if ((count == MaximumDigits) || !char.IsAsciiHexDigit((char)character))
                return false;

            digits[count++] = character;
        }

        // The data always has an even number of digits, so this is the only difference that doesn't depend on spaces.
        // A line that was cut off within a byte is mistaken for the other kind, but then the ID or the frame type is never valid.
        bool isStandardId = (count % 2) != 0;
        int idDigits = isStandardId ? StandardIdDigits : ExtendedIdDigits;
        if ((count <= idDigits) || (count > idDigits + (2 * MaximumDataLength)))
            return false;

        Span<byte> bytes = stackalloc byte[sizeof(uint) + MaximumDataLength];
        bytes.Clear();
        int offset = (2 * sizeof(uint)) - idDigits;
        for (int i = 0; i < count; i++)
        {
            int value = digits[i] <= '9' ? digits[i] - '0' : (digits[i] | 0x20) - 'a' + 10;
            bytes[(offset + i) / 2] |= (byte)((offset + i) % 2 == 0 ? value << 4 : value);
        }

        uint id = BinaryPrimitives.ReadUInt32BigEndian(bytes);
        if (id > (isStandardId ? MaximumStandardId : MaximumExtendedId))
            return false;

        return TryAdd(id, bytes[sizeof(uint)..((offset + count) / 2)]);
    }

    private bool TryAdd(uint id, ReadOnlySpan<byte> data) => (data[0] >> 4) switch
    {
        0 => TryAddSingleFrame(id, data),
        1 => TryAddFirstFrame(id, data),
        2 => TryAddConsecutiveFrame(id, data),
        3 => true, // Flow control, which contains no data.
        _ => false
    };

    private bool TryAddSingleFrame(uint id, ReadOnlySpan<byte> data)
    {
        int length = data[0];
        if ((length == 0) || (length >= data.Length))
            return false;

        messages.Add(new EcuMessage(id, data.Slice(1, length).ToArray()));
        return true;
    }

    private bool TryAddFirstFrame(uint id, ReadOnlySpan<byte> data)
    {
        // Only messages that don't fit into a single frame are split.
        int length = data.Length == MaximumDataLength ? BinaryPrimitives.ReadUInt16BigEndian(data) & 0xFFF : 0;
        if (length < MaximumDataLength)
            return false;

        // An ECU sends one message after the other, so an older one will never be completed.
        bool isMissingFrames = _partialMessages.RemoveAll(x => x.Id == id) > 0;
        _partialMessages.Add(new PartialMessage(id, length, data[2..]));
        return !isMissingFrames;
    }

    private bool TryAddConsecutiveFrame(uint id, ReadOnlySpan<byte> data)
    {
        PartialMessage? message = _partialMessages.Find(x => x.Id == id);
        if ((message == null) || !message.TryAdd(data[0] & 0xF, data[1..]))
            return false;

        if (message.IsComplete)
        {
            _partialMessages.Remove(message);
            messages.Add(new EcuMessage(id, message.Data));
        }

        return true;
    }

    #endregion

    #region Classes

    private sealed class PartialMessage
    {
        #region Constants

        private const int FirstFrameLength = MaximumDataLength - 2;
        private const int ConsecutiveFrameLength = MaximumDataLength - 1;

        #endregion

        #region Properties & Fields

        private readonly bool[] _isReceived;
        private int _missingFrames;
        private int _nextFrame;

        public uint Id { get; }
        public byte[] Data { get; }
        public bool IsComplete => _missingFrames == 0;

        #endregion

        #region Constructors

        public PartialMessage(uint id, int length, ReadOnlySpan<byte> firstFrame)
        {
            this.Id = id;
            this.Data = new byte[length];
            this._missingFrames = (length - FirstFrameLength + ConsecutiveFrameLength - 1) / ConsecutiveFrameLength;
            this._isReceived = new bool[_missingFrames];

            firstFrame.CopyTo(Data);
        }

        #endregion

        #region Methods

        public bool TryAdd(int sequenceNumber, ReadOnlySpan<byte> frame)
        {
            // The number starts with 1 and has only four bits. The datasheet warns that frames can be out of order by a few places, so this takes the closest match.
            int difference = (sequenceNumber - 1 - _nextFrame) & 0xF;
            int index = _nextFrame + (difference < 8 ? difference : difference - 16);
            if ((index < 0) || (index >= _isReceived.Length))
                return false;

            Span<byte> target = Data.AsSpan(FirstFrameLength + (index * ConsecutiveFrameLength));
            if (target.Length > ConsecutiveFrameLength)
                target = target[..ConsecutiveFrameLength];

            if (frame.Length < target.Length)
                return false;

            if (_isReceived[index])
                return true;

            // The last frame is filled up with bytes that don't belong to the message.
            frame[..target.Length].CopyTo(target);
            _isReceived[index] = true;
            _missingFrames--;
            _nextFrame = Math.Max(_nextFrame, index + 1);
            return true;
        }

        #endregion
    }

    #endregion
}