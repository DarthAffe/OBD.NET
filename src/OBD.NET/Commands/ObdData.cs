using System;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace OBD.NET.Commands;

/// <summary>
/// Provides access to the data bytes of a response. Values with more than one byte start with the most significant byte, as is usual for OBD-II.
/// </summary>
/// <remarks>
/// PID tables often name the bytes A, B, C and so on. A is the byte at index 0, B the one at index 1.
/// </remarks>
[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The methods are named after the type they read.")]
public readonly ref struct ObdData
{
    #region Properties & Fields

    /// <summary>
    /// Gets all data bytes.
    /// </summary>
    public ReadOnlySpan<byte> Bytes { get; }

    /// <summary>
    /// Gets the number of data bytes.
    /// </summary>
    public int Length => Bytes.Length;

    /// <summary>
    /// Gets a single data byte.
    /// </summary>
    /// <param name="index">The index of the byte.</param>
    /// <returns>The byte.</returns>
    public byte this[int index] => Bytes[index];

    #endregion

    #region Constructors

    internal ObdData(ReadOnlySpan<byte> bytes)
    {
        this.Bytes = bytes;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reads one byte as a signed number.
    /// </summary>
    /// <param name="index">The index of the byte.</param>
    /// <returns>The number.</returns>
    public sbyte Int8(int index) => (sbyte)Bytes[index];

    /// <summary>
    /// Reads two bytes as an unsigned number.
    /// </summary>
    /// <param name="index">The index of the first byte.</param>
    /// <returns>The number.</returns>
    public ushort UInt16(int index) => BinaryPrimitives.ReadUInt16BigEndian(Bytes[index..]);

    /// <summary>
    /// Reads two bytes as a signed number.
    /// </summary>
    /// <param name="index">The index of the first byte.</param>
    /// <returns>The number.</returns>
    public short Int16(int index) => BinaryPrimitives.ReadInt16BigEndian(Bytes[index..]);

    /// <summary>
    /// Reads four bytes as an unsigned number.
    /// </summary>
    /// <param name="index">The index of the first byte.</param>
    /// <returns>The number.</returns>
    public uint UInt32(int index) => BinaryPrimitives.ReadUInt32BigEndian(Bytes[index..]);

    /// <summary>
    /// Reads four bytes as a signed number.
    /// </summary>
    /// <param name="index">The index of the first byte.</param>
    /// <returns>The number.</returns>
    public int Int32(int index) => BinaryPrimitives.ReadInt32BigEndian(Bytes[index..]);

    /// <summary>
    /// Checks if a single bit is set.
    /// </summary>
    /// <param name="index">The index of the byte containing the bit.</param>
    /// <param name="bit">The number of the bit, from 0 for the least to 7 for the most significant one.</param>
    /// <returns><c>true</c> if the bit is set, otherwise <c>false</c>.</returns>
    public bool Bit(int index, int bit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bit, 7);

        return (Bytes[index] & (1 << bit)) != 0;
    }

    #endregion
}