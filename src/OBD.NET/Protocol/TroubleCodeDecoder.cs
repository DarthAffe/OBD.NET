using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using OBD.NET.Values;

namespace OBD.NET.Protocol;

/// <summary>
/// Reads the lists of trouble codes.
/// </summary>
internal static class TroubleCodeDecoder
{
    #region Methods

    /// <summary>
    /// Reads the trouble codes of a message.
    /// </summary>
    /// <param name="data">The data without the repeated service.</param>
    /// <param name="isCan">Whether the car uses CAN. Only then there is a byte with the number of codes in front of them.</param>
    /// <returns>The codes. Can be empty.</returns>
    /// <exception cref="ArgumentException">The data doesn't have the expected length, or the number of codes is wrong.</exception>
    public static TroubleCode[] Decode(ReadOnlySpan<byte> data, bool isCan)
    {
        ReadOnlySpan<byte> bytes = isCan ? data[1..] : data;
        List<TroubleCode> codes = [];
        for (int i = 0; i < bytes.Length; i += 2)
        {
            // The older protocols always send three codes and fill the unused ones with zeros. This throws if only half of a code is left.
            ushort value = BinaryPrimitives.ReadUInt16BigEndian(bytes[i..]);
            if (value != 0)
                codes.Add(new TroubleCode(value));
        }

        if (isCan && ((bytes.Length / 2 < data[0]) || (codes.Count > data[0])))
            throw new ArgumentException("The number of trouble codes is wrong.", nameof(data));

        return [.. codes];
    }

    #endregion
}