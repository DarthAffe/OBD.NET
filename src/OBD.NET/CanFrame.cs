using System;
using System.Globalization;

namespace OBD.NET;

/// <summary>
/// A single message from the CAN bus of a car. What it means is only known to the manufacturer.
/// </summary>
public sealed class CanFrame
{
    #region Constants

    private const uint MaximumStandardId = 0x7FF;
    private const uint MaximumExtendedId = 0x1FFFFFFF;
    private const int MaximumDataLength = 8;

    private const int StandardIdDigits = 3;
    private const int ExtendedIdDigits = 8;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the ID. It tells what the message contains and not who should receive it.
    /// </summary>
    public uint Id { get; }

    /// <summary>
    /// Gets a value indicating whether the ID has 29 bits instead of 11.
    /// </summary>
    public bool HasExtendedId { get; }

    /// <summary>
    /// Gets the data, which can have up to eight bytes.
    /// </summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>
    /// Gets a value indicating whether messages between the last one and this one may be missing, for example because the car has sent them faster than the adapter could pass them on.
    /// </summary>
    public bool FollowsGap { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Creates a message. Apps only need this for their own tests.
    /// </summary>
    /// <param name="id">The ID.</param>
    /// <param name="hasExtendedId">Tells whether the ID has 29 bits instead of 11.</param>
    /// <param name="data">The data.</param>
    /// <param name="followsGap">Tells whether messages before this one may be missing.</param>
    /// <exception cref="ArgumentException">The ID has too many bits, or there are more than eight bytes.</exception>
    public CanFrame(uint id, bool hasExtendedId, ReadOnlyMemory<byte> data, bool followsGap = false)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(id, hasExtendedId ? MaximumExtendedId : MaximumStandardId);
        if (data.Length > MaximumDataLength)
            throw new ArgumentException("A message can't have more than eight bytes.", nameof(data));

        this.Id = id;
        this.HasExtendedId = hasExtendedId;
        this.Data = data;
        this.FollowsGap = followsGap;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reads a line of the adapter. The headers have to be turned on and the data length off.
    /// </summary>
    /// <returns><c>null</c> if the line is something else or damaged.</returns>
    internal static CanFrame? Parse(ReadOnlySpan<byte> line, bool followsGap)
    {
        // Not every adapter can turn the spaces off.
        Span<byte> digits = stackalloc byte[ExtendedIdDigits + (MaximumDataLength * 2)];
        int count = 0;
        foreach (byte value in line)
        {
            if (value == (byte)' ')
                continue;

            if ((count == digits.Length) || !char.IsAsciiHexDigit((char)value))
                return null;

            digits[count++] = value;
        }

        // The data always has an even number of digits, so this is the only difference between the two formats.
        bool hasExtendedId = count % 2 == 0;
        int idLength = hasExtendedId ? ExtendedIdDigits : StandardIdDigits;
        if (count < idLength)
            return null;

        uint id = uint.Parse(digits[..idLength], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        if ((id > (hasExtendedId ? MaximumExtendedId : MaximumStandardId)) || (count - idLength > MaximumDataLength * 2))
            return null;

        return new CanFrame(id, hasExtendedId, Convert.FromHexString(digits[idLength..count]), followsGap);
    }

    /// <summary>
    /// Returns the ID and the data as hexadecimal numbers, for example <c>1A0 00 3C FF</c>.
    /// </summary>
    public override string ToString()
    {
        string id = HasExtendedId ? $"{Id:X8}" : $"{Id:X3}";
        return Data.IsEmpty ? id : $"{id} {BitConverter.ToString(Data.ToArray()).Replace('-', ' ')}";
    }

    #endregion
}