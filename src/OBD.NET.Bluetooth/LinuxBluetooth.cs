using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Uses the classic Bluetooth of Linux.
/// </summary>
[SupportedOSPlatform("linux")]
internal static unsafe class LinuxBluetooth
{
    #region Constants

    private const int StreamType = 1;
    private const int PacketType = 5;
    private const int CloseOnExecute = 0x80000;

    private const int PacketProtocol = 0;
    private const int SerialPortProtocol = 3;

    // Larger than any answer: devices send at most 672 bytes unless a program asks for more.
    private const int MaxAnswerLength = 4096;

    #endregion

    #region Methods

    public static Stream Connect(ulong address, TimeSpan timeout)
    {
        long start = Stopwatch.GetTimestamp();

        // Unlike Windows, Linux doesn't look up the channel by itself.
        byte channel;
        using (Socket socket = CreateSocket(LinuxEndPoint.Family, PacketType, PacketProtocol))
        {
            channel = BluetoothSocket.Run(socket, timeout, () =>
            {
                socket.Connect(LinuxEndPoint.ForServiceDiscovery(address));
                return ServiceDiscovery.FindSerialPort(request => Exchange(socket, request));
            });
        }

        return BluetoothSocket.Connect(CreateSocket(LinuxEndPoint.Family, StreamType, SerialPortProtocol), LinuxEndPoint.ForSerialPort(address, channel), timeout - Stopwatch.GetElapsedTime(start));
    }

    /// <summary>
    /// Creates a socket with the numbers of Linux, because .NET refuses families it doesn't know.
    /// </summary>
    internal static Socket CreateSocket(int family, int type, int protocol)
    {
        // The C library has a different file name on each distribution, but it is always loaded already.
        delegate* unmanaged<int, int, int, int> create = (delegate* unmanaged<int, int, int, int>)NativeLibrary.GetExport(NativeLibrary.GetMainProgramHandle(), "socket");

        int handle = create(family, type | CloseOnExecute, protocol);
        if (handle < 0)
            throw CreateException(Marshal.GetLastSystemError());

        Socket socket = new(new SafeSocketHandle(handle, true));

        // This looks useless, but from now on .NET waits by itself instead of blocking in the system. Only then closing the socket ends every waiting call.
        socket.Blocking = false;
        socket.Blocking = true;

        return socket;
    }

    internal static SocketException CreateException(int error)
        => error switch
        {
            1 or 13 => new SocketException((int)SocketError.AccessDenied, "The system doesn't allow this app to use Bluetooth."),
            93 or 97 => new SocketException((int)SocketError.AddressFamilyNotSupported, "This system has no support for Bluetooth."),
            _ => new SocketException((int)SocketError.SocketError, $"Bluetooth can't be used (error {error}).")
        };

    private static byte[] Exchange(Socket socket, byte[] request)
    {
        socket.Send(request);

        byte[] answer = new byte[MaxAnswerLength];
        return answer[..socket.Receive(answer)];
    }

    #endregion
}