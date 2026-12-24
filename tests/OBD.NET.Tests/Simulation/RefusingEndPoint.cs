using System;
using System.Net;
using System.Net.Sockets;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// A network address of this computer that refuses connections. No other program can use it until this is disposed.
/// </summary>
/// <remarks>
/// It belongs to one end of an existing connection. A port that is only reserved would be easier, but macOS doesn't answer there at all.
/// </remarks>
internal sealed class RefusingEndPoint : IDisposable
{
    #region Properties & Fields

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Socket _socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

    public IPEndPoint Address { get; }

    #endregion

    #region Constructors

    public RefusingEndPoint()
    {
        _listener.Start();
        _socket.Connect(_listener.LocalEndpoint);
        this.Address = (IPEndPoint)_socket.LocalEndPoint!;
    }

    #endregion

    #region Methods

    public void Dispose()
    {
        _socket.Dispose();
        _listener.Dispose();
    }

    #endregion
}