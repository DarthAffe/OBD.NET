using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using OBD.NET.Connections;
using OBD.NET.Simulation;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// Makes a <see cref="SimulatedAdapter"/> reachable through a real network connection on this computer. It accepts one connection at a time, like real adapters.
/// </summary>
internal sealed class NetworkAdapter : IDisposable
{
    #region Properties & Fields

    private readonly ObdConnection _adapter;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private volatile Socket? _socket;

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    #endregion

    #region Constructors

    public NetworkAdapter(ObdConnection adapter)
    {
        this._adapter = adapter;

        _listener.Start();
        StartThread(Accept);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Ends the current connection as if the adapter was turned off properly.
    /// </summary>
    public void Disconnect() => _socket?.Shutdown(SocketShutdown.Both);

    public void Dispose()
    {
        _listener.Stop();
        _socket?.Dispose();
    }

    private void Accept()
    {
        try
        {
            while (true)
            {
                using Socket socket = _socket = _listener.AcceptSocket();
                socket.NoDelay = true;
                using NetworkStream network = new(socket);
                using Stream adapter = _adapter.Open();

                Thread answers = StartThread(() => Copy(adapter, network));
                Copy(network, adapter);
                adapter.Dispose();
                answers.Join();
            }
        }
        catch (Exception exception) when (exception is SocketException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The test has ended, maybe right after the connection was accepted.
        }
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
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The connection has ended.
        }
    }

    // The thread pool stays free, because blocking it would disturb other tests.
    private static Thread StartThread(ThreadStart action)
    {
        Thread thread = new(action) { IsBackground = true };
        thread.Start();
        return thread;
    }

    #endregion
}