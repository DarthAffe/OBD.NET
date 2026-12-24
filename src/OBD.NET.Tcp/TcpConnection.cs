using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Connections;

namespace OBD.NET.Tcp;

/// <summary>
/// Connects to an adapter through the network. This is meant for WiFi adapters.
/// </summary>
/// <remarks>
/// <para>
/// Most WiFi adapters create their own network, and the device has to join it first. Phones may still use the mobile network because the one of the adapter has no internet access.
/// In this case the app has to tell the system to use the WiFi, or the user has to turn off mobile data.
/// </para>
/// <para>
/// If the adapter can't be reached, connecting fails with a <see cref="SocketException"/> after 10 seconds at the latest.
/// </para>
/// <para>
/// The connection is neither encrypted nor protected by a password. Everybody in the same network can reach the adapter.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using ObdClient client = ObdClient.Connect(new TcpConnection("192.168.0.10"));
/// </code>
/// </example>
public sealed class TcpConnection : ObdConnection
{
    #region Constants

    private const int DefaultPort = 35000;

    // TCP_USER_TIMEOUT of Linux, which .NET has no name for.
    private const int LinuxUserTimeout = 18;

    private static readonly TimeSpan LostAfter = TimeSpan.FromSeconds(20);

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the IP address or the name of the adapter.
    /// </summary>
    public string Host { get; }

    /// <summary>
    /// Gets the port of the adapter.
    /// </summary>
    public int Port { get; }

    /// <inheritdoc />
    public override string Name => Host.Contains(':') ? $"[{Host}]:{Port}" : $"{Host}:{Port}";

    /// <summary>
    /// Gets how long the adapter may take to accept the connection. The systems wait between 20 seconds and more than two minutes by themselves.
    /// </summary>
    internal TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(10);

    #endregion

    #region Constructors

    /// <summary>
    /// Describes the connection. It is not opened yet.
    /// </summary>
    /// <param name="host">The IP address or the name of the adapter. Many WiFi adapters use <c>192.168.0.10</c>.</param>
    /// <param name="port">The port of the adapter. Many WiFi adapters use the default of 35000.</param>
    public TcpConnection(string host, int port = DefaultPort)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(port);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, ushort.MaxValue);

        this.Host = host;
        this.Port = port;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override Stream Open()
    {
        Socket socket = CreateSocket();
        using CancellationTokenSource timeout = new(ConnectTimeout);
        try
        {
            // Closing the socket is the only way to end a blocking attempt.
            using (timeout.Token.Register(socket.Dispose))
                socket.Connect(Host, Port);

            // The time can be over just after the connection was established.
            timeout.Token.ThrowIfCancellationRequested();
            return new NetworkStream(socket, true);
        }
        catch
        {
            socket.Dispose();
            if (timeout.IsCancellationRequested)
                throw new SocketException((int)SocketError.TimedOut);

            throw;
        }
    }

    /// <inheritdoc />
    protected override async ValueTask<Stream> OpenAsync(CancellationToken cancellationToken)
    {
        Socket socket = CreateSocket();
        using CancellationTokenSource timeout = new(ConnectTimeout);
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            await socket.ConnectAsync(Host, Port, cancellation.Token).ConfigureAwait(false);
            return new NetworkStream(socket, true);
        }
        catch (Exception exception)
        {
            socket.Dispose();
            if (exception is not OperationCanceledException)
                throw;

            cancellationToken.ThrowIfCancellationRequested();
            throw new SocketException((int)SocketError.TimedOut);
        }
    }

    private static Socket CreateSocket()
    {
        // The commands are tiny and must not wait for more data.
        Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

        // Without this, Linux needs at least 13 minutes to notice that the adapter is gone.
        if (OperatingSystem.IsLinux() || OperatingSystem.IsAndroid())
            socket.SetRawSocketOption((int)SocketOptionLevel.Tcp, LinuxUserTimeout, BitConverter.GetBytes((int)LostAfter.TotalMilliseconds));

        return socket;
    }

    #endregion
}