using System;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace OBD.NET.Bluetooth;

/// <summary>
/// The serial port service of a Bluetooth device, in the format of Windows (SOCKADDR_BTH).
/// </summary>
internal sealed class RfcommEndPoint(ulong address) : EndPoint
{
    #region Constants

    // .NET has no names for these.
    public const AddressFamily Family = (AddressFamily)32;
    public const ProtocolType Protocol = (ProtocolType)3;

    // There is no padding between the fields.
    private const int Size = 30;
    private const int AddressOffset = 2;
    private const int ServiceOffset = 10;

    private static readonly Guid SerialPortService = new("00001101-0000-1000-8000-00805F9B34FB");

    #endregion

    #region Properties & Fields

    public override AddressFamily AddressFamily => Family;

    #endregion

    #region Methods

    public override SocketAddress Serialize()
    {
        SocketAddress result = new(Family, Size);
        Span<byte> buffer = result.Buffer.Span;
        BinaryPrimitives.WriteUInt64LittleEndian(buffer[AddressOffset..], address);
        SerialPortService.TryWriteBytes(buffer[ServiceOffset..]);

        // The channel at the end stays 0, so Windows asks the device which one the service uses.
        return result;
    }

    // .NET adds this to the message of the exception.
    public override string ToString() => $"{address:X12}";

    #endregion
}