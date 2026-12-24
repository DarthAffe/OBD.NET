using System;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace OBD.NET.Bluetooth;

/// <summary>
/// A service of a Bluetooth device, in the format of Linux.
/// </summary>
internal sealed class LinuxEndPoint : EndPoint
{
    #region Constants

    public const int Family = 31;

    // The sizes include one unused byte at the end.
    private const int SerialPortSize = 10;
    private const int ServiceDiscoverySize = 14;

    private const int AddressLength = 6;
    private const ushort ServiceDiscoveryNumber = 1;

    #endregion

    #region Properties & Fields

    private readonly byte[] _data;
    private readonly ulong _address;

    // .NET doesn't know the family on Linux and would refuse it.
    public override AddressFamily AddressFamily => AddressFamily.Unspecified;

    #endregion

    #region Constructors

    private LinuxEndPoint(ulong address, int size, int addressOffset)
    {
        this._address = address;
        this._data = new byte[size];

        MemoryMarshal.Write(_data, (ushort)Family);

        Span<byte> buffer = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64LittleEndian(buffer, address);
        buffer[..AddressLength].CopyTo(_data.AsSpan(addressOffset));
    }

    #endregion

    #region Methods

    /// <summary>
    /// The serial port with the given channel (sockaddr_rc).
    /// </summary>
    public static LinuxEndPoint ForSerialPort(ulong address, byte channel)
    {
        LinuxEndPoint endPoint = new(address, SerialPortSize, 2);
        endPoint._data[8] = channel;
        return endPoint;
    }

    /// <summary>
    /// The service that lists the other services (sockaddr_l2).
    /// </summary>
    public static LinuxEndPoint ForServiceDiscovery(ulong address)
    {
        LinuxEndPoint endPoint = new(address, ServiceDiscoverySize, 4);
        BinaryPrimitives.WriteUInt16LittleEndian(endPoint._data.AsSpan(2), ServiceDiscoveryNumber);
        return endPoint;
    }

    public override SocketAddress Serialize()
    {
        SocketAddress result = new(AddressFamily.Unspecified, _data.Length);
        _data.CopyTo(result.Buffer.Span);
        return result;
    }

    // .NET adds this to the message of the exception.
    public override string ToString() => $"{_address:X12}";

    #endregion
}