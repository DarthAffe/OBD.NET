using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace OBD.NET.Simulation;

/// <summary>
/// Makes a <see cref="SimulatedAdapter"/> reachable through the network, like a WiFi adapter. This way a whole app can be tried without changing it.
/// </summary>
/// <remarks>
/// <para>
/// Only programs on this computer can connect, with the address <c>127.0.0.1</c>. In the Android emulator, <c>10.0.2.2</c> leads to the same address.
/// </para>
/// <para>
/// Like most real adapters it only works with one connection at a time. The next one has to wait until the previous one has ended.
/// To end a connection, use <see cref="SimulatedAdapter.Disconnect"/>. It is possible to connect again afterwards.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using NetworkAdapter network = new(adapter);
///
/// // In the app, which can be another program:
/// using ObdClient client = ObdClient.Connect(new TcpConnection("127.0.0.1"));
/// </code>
/// </example>
public sealed class NetworkAdapter : IDisposable
{
    #region Constants

    private const int DefaultPort = 35000;

    #endregion

    #region Properties & Fields

    private readonly SimulatedAdapter _adapter;
    private readonly TcpListener _listener;
    private readonly Thread _thread;

    private volatile Socket? _socket;
    private volatile bool _isDisposed;

    /// <summary>
    /// Gets the port the adapter can be reached with.
    /// </summary>
    public int Port { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Starts to accept connections.
    /// </summary>
    /// <param name="adapter">The adapter that answers.</param>
    /// <param name="port">The port. The default of 35000 is the same as for many real adapters. With 0 the system chooses a free one, see <see cref="Port"/>.</param>
    /// <exception cref="SocketException">The port is already in use.</exception>
    public NetworkAdapter(SimulatedAdapter adapter, int port = DefaultPort)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentOutOfRangeException.ThrowIfNegative(port);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, ushort.MaxValue);

        this._adapter = adapter;
        this._listener = new TcpListener(IPAddress.Loopback, port);

        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _thread = StartThread(AcceptConnections);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Ends the current connection and doesn't accept new ones anymore. The <see cref="SimulatedAdapter"/> can be used for something else afterwards.
    /// </summary>
    public void Dispose()
    {
        _isDisposed = true;
        _listener.Stop();
        _socket?.Dispose();
        _thread.Join();
    }

    private void AcceptConnections()
    {
        while (!_isDisposed)
        {
            try
            {
                using Socket socket = _socket = _listener.AcceptSocket();

                // It may have been accepted at the last moment. In this case nobody else closes it.
                if (!_isDisposed)
                    Serve(socket);
            }
            catch (Exception exception) when (exception is SocketException or IOException or ObjectDisposedException or InvalidOperationException)
            {
                // The connection is already gone, someone else uses the simulated adapter, or this one was disposed.
            }
        }
    }

    private void Serve(Socket socket)
    {
        socket.NoDelay = true;
        using NetworkStream network = new(socket);
        using Stream adapter = _adapter.Connect();

        Thread answers = StartThread(() =>
        {
            Copy(adapter, network);
            Close(socket);
        });

        Copy(network, adapter);
        adapter.Dispose();
        answers.Join();
    }

    // Unlike Stream.CopyTo this ends silently when one of the sides is closed.
    private static void Copy(Stream source, Stream target)
    {
        try
        {
            byte[] buffer = new byte[1024];
            int count;
            while ((count = source.Read(buffer)) > 0)
                target.Write(buffer, 0, count);
        }
        catch
        {
            // The connection has ended. The simulated adapter can use any exception for this.
        }
    }

    // Tells the client that nothing will follow, and also ends the read that waits for its next command.
    private static void Close(Socket socket)
    {
        try
        {
            socket.Shutdown(SocketShutdown.Both);
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
            // The client was faster.
        }
    }

    // The thread pool stays free for the app.
    private static Thread StartThread(ThreadStart action)
    {
        Thread thread = new(action) { IsBackground = true, Name = "OBD.NET.Simulation" };
        thread.Start();
        return thread;
    }

    #endregion
}