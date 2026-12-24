using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace OBD.NET.Bluetooth;

/// <summary>
/// The parts of a connection that are the same on all systems.
/// </summary>
internal static class BluetoothSocket
{
    #region Methods

    /// <summary>
    /// Connects the socket. The returned stream owns it, and it is closed if this fails.
    /// </summary>
    public static NetworkStream Connect(Socket socket, EndPoint endPoint, TimeSpan timeout)
        => Run(socket, timeout, () =>
        {
            socket.Connect(endPoint);
            return new NetworkStream(socket, true);
        });

    /// <summary>
    /// Runs something that uses the socket and closes the socket if it fails or takes too long.
    /// </summary>
    /// <param name="socket">The socket, or what closes it. Disposing it has to end every waiting call.</param>
    /// <param name="timeout">How long the <paramref name="action"/> may take.</param>
    /// <param name="action">What to do with the socket.</param>
    public static T Run<T>(IDisposable socket, TimeSpan timeout, Func<T> action)
    {
        using CancellationTokenSource cancellation = new(timeout > TimeSpan.Zero ? timeout : TimeSpan.Zero);
        try
        {
            T result;

            // Closing the socket is the only way to end a blocking call.
            using (cancellation.Token.Register(socket.Dispose))
                result = action();

            // The time can be over just after the action has finished.
            cancellation.Token.ThrowIfCancellationRequested();
            return result;
        }
        catch
        {
            socket.Dispose();
            if (cancellation.IsCancellationRequested)
                throw new SocketException((int)SocketError.TimedOut);

            throw;
        }
    }

    #endregion
}