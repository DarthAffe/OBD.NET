using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Asks a Bluetooth device for the channel of its serial port, with the Service Discovery Protocol (SDP).
/// </summary>
internal static class ServiceDiscovery
{
    #region Constants

    private const byte SearchRequest = 0x06;
    private const byte SearchResponse = 0x07;
    private const int HeaderLength = 5;
    private const int CountLength = 2;
    private const int MaxContinuationLength = 16;

    private const byte MaxChannel = 30;

    // Broken devices must not keep the app busy forever.
    private const int MaxTotalLength = 65535;
    private const int MaxDepth = 8;

    // The search for the serial port service (1101), up to 512 bytes per answer, and only the attribute with its protocols (0004).
    private static ReadOnlySpan<byte> SearchParameters => [0x35, 0x03, 0x19, 0x11, 0x01, 0x02, 0x00, 0x35, 0x03, 0x09, 0x00, 0x04];

    // The id of the protocol for serial ports (RFCOMM). Devices may shorten it to the first 4 or to the bytes 3 and 4.
    private static ReadOnlySpan<byte> SerialPortProtocol => [0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x10, 0x00, 0x80, 0x00, 0x00, 0x80, 0x5F, 0x9B, 0x34, 0xFB];

    #endregion

    #region Methods

    /// <summary>
    /// Returns the channel of the first serial port.
    /// </summary>
    /// <param name="exchange">Sends a request to the device and returns the answer. An empty one means that the device has closed the connection.</param>
    /// <exception cref="SocketException">The device has no serial port, or its answer is invalid.</exception>
    public static byte FindSerialPort(Func<byte[], byte[]> exchange)
    {
        List<byte> services = [];
        byte[] continuation = [];
        ushort transaction = 0;

        // Long answers come in parts. Each one contains what the device needs to send the next.
        do
        {
            transaction++;
            byte[] answer = exchange(CreateRequest(transaction, continuation));
            if (!TryReadAnswer(answer, transaction, out ReadOnlySpan<byte> part, out ReadOnlySpan<byte> next) || (services.Count + part.Length > MaxTotalLength))
                throw new SocketException((int)SocketError.SocketError, "The device sent an invalid answer when it was asked for its serial port.");

            services.AddRange(part);
            continuation = next.ToArray();
        }
        while (continuation.Length > 0);

        return FindChannel(CollectionsMarshal.AsSpan(services), 0)
               ?? throw new SocketException((int)SocketError.ConnectionRefused, "The device has no serial port. It may not be an adapter, or it only supports Bluetooth Low Energy.");
    }

    private static byte[] CreateRequest(ushort transaction, ReadOnlySpan<byte> continuation)
    {
        int length = SearchParameters.Length + 1 + continuation.Length;

        byte[] request = new byte[HeaderLength + length];
        request[0] = SearchRequest;
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(1), transaction);
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(3), (ushort)length);
        SearchParameters.CopyTo(request.AsSpan(HeaderLength));
        request[HeaderLength + SearchParameters.Length] = (byte)continuation.Length;
        continuation.CopyTo(request.AsSpan(HeaderLength + SearchParameters.Length + 1));
        return request;
    }

    private static bool TryReadAnswer(ReadOnlySpan<byte> answer, ushort transaction, out ReadOnlySpan<byte> part, out ReadOnlySpan<byte> continuation)
    {
        part = default;
        continuation = default;

        if ((answer.Length < HeaderLength + CountLength)
            || (answer[0] != SearchResponse)
            || (BinaryPrimitives.ReadUInt16BigEndian(answer[1..]) != transaction)
            || (BinaryPrimitives.ReadUInt16BigEndian(answer[3..]) != answer.Length - HeaderLength))
            return false;

        int count = BinaryPrimitives.ReadUInt16BigEndian(answer[HeaderLength..]);
        ReadOnlySpan<byte> rest = answer[(HeaderLength + CountLength)..];

        // An empty part would make no progress. The byte after it is the length of the continuation.
        if ((count == 0) || (rest.Length <= count))
            return false;

        part = rest[..count];
        continuation = rest[(count + 1)..];
        return (continuation.Length == rest[count]) && (continuation.Length <= MaxContinuationLength);
    }

    // The channel is in a list that starts with the id of the protocol. Only the attribute with the protocols was requested, so the lists around it don't matter.
    private static byte? FindChannel(ReadOnlySpan<byte> data, int depth)
    {
        while (TryReadElement(ref data, out ElementType type, out ReadOnlySpan<byte> value))
        {
            if (type is not (ElementType.Sequence or ElementType.Alternative))
                continue;

            byte? channel = ReadChannel(value);
            if ((channel == null) && (depth < MaxDepth))
                channel = FindChannel(value, depth + 1);

            if (channel != null)
                return channel;
        }

        return null;
    }

    private static byte? ReadChannel(ReadOnlySpan<byte> protocol)
    {
        if (!TryReadElement(ref protocol, out ElementType idType, out ReadOnlySpan<byte> id) || (idType != ElementType.Id) || !IsSerialPortProtocol(id))
            return null;

        if (!TryReadElement(ref protocol, out ElementType channelType, out ReadOnlySpan<byte> channel) || (channelType != ElementType.UnsignedInteger) || (channel.Length != 1))
            return null;

        return channel[0] is >= 1 and <= MaxChannel ? channel[0] : null;
    }

    private static bool IsSerialPortProtocol(ReadOnlySpan<byte> id)
        => id.SequenceEqual(id.Length switch
        {
            2 => SerialPortProtocol[2..4],
            4 => SerialPortProtocol[..4],
            _ => SerialPortProtocol
        });

    // Every element starts with a byte that contains its type and size. The size can also follow in 1, 2 or 4 bytes.
    private static bool TryReadElement(ref ReadOnlySpan<byte> data, out ElementType type, out ReadOnlySpan<byte> value)
    {
        type = default;
        value = default;
        if (data.IsEmpty)
            return false;

        type = (ElementType)(data[0] >> 3);
        int size = data[0] & 0x07;
        ReadOnlySpan<byte> rest = data[1..];

        long length = type == ElementType.Nothing ? 0 : 1 << size;
        if (size > 4)
        {
            int sizeLength = 1 << (size - 5);
            if (rest.Length < sizeLength)
                return false;

            length = 0;
            foreach (byte part in rest[..sizeLength])
                length = (length << 8) | part;

            rest = rest[sizeLength..];
        }

        if (rest.Length < length)
            return false;

        value = rest[..(int)length];
        data = rest[(int)length..];
        return true;
    }

    #endregion

    #region Data

    private enum ElementType
    {
        Nothing = 0,
        UnsignedInteger = 1,
        Id = 3,
        Sequence = 6,
        Alternative = 7
    }

    #endregion
}