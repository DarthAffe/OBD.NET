using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Connections;
using OBD.NET.Tcp;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests.Tcp;

/// <summary>
/// Tests the connection with a simulated adapter, but through the real network of this computer.
/// </summary>
[TestClass]
public class TcpConnectionTests
{
    #region Constants

    private const int Timeout = 20_000;
    private const string Host = "127.0.0.1";

    #endregion

    #region Methods

    [TestMethod]
    public void Uses_the_usual_port_by_default()
    {
        TcpConnection connection = new("192.168.0.10");

        Assert.AreEqual("192.168.0.10", connection.Host);
        Assert.AreEqual(35000, connection.Port);
        Assert.AreEqual("192.168.0.10:35000", connection.Name);
    }

    [TestMethod]
    [DataRow("obd.local", 1, "obd.local:1")]
    [DataRow("fe80::1", 65535, "[fe80::1]:65535")]
    public void Uses_another_address(string host, int port, string name)
        => Assert.AreEqual(name, new TcpConnection(host, port).Name);

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    public void Refuses_a_missing_host(string? host)
        => Assert.Throws<ArgumentException>(() => new TcpConnection(host!));

    [TestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(65536)]
    public void Refuses_an_impossible_port(int port)
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TcpConnection(Host, port));

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Works_with_the_client(bool isAsync)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using NetworkAdapter network = new(adapter);
        TcpConnection connection = new(Host, network.Port);

        // Twice, because the adapter has to be free again.
        for (int i = 0; i < 2; i++)
        {
            ObdClient client = await Connect(connection, isAsync);
            Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
            Assert.AreEqual(50, (await client.QueryAsync(Pids.VehicleSpeed)).Value.KilometersPerHour);

            if (isAsync)
                await client.DisposeAsync();
            else
                client.Dispose();

            // The last command still arrives, although the connection is closed right after it.
            await WaitUntil(() => !adapter.IsOpen);
            Assert.AreEqual("ATPC", adapter.Commands[^1]);
        }
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Fails_if_nothing_listens(bool isAsync)
    {
        // Reserves the port without listening to it.
        using Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        TcpConnection connection = new(Host, ((IPEndPoint)socket.LocalEndPoint!).Port);

        SocketException exception = await Assert.ThrowsExactlyAsync<SocketException>(() => Connect(connection, isAsync));
        Assert.AreEqual(SocketError.ConnectionRefused, exception.SocketErrorCode);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Gives_up_after_a_while(bool isAsync)
    {
        using NetworkAdapter network = new(CreateAdapter());
        TcpConnection connection = new(Host, network.Port) { ConnectTimeout = TimeSpan.Zero };

        SocketException exception = await Assert.ThrowsExactlyAsync<SocketException>(() => Open(connection, isAsync));
        Assert.AreEqual(SocketError.TimedOut, exception.SocketErrorCode);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Can_be_cancelled()
    {
        using NetworkAdapter network = new(CreateAdapter());
        ObdConnection connection = new TcpConnection(Host, network.Port);
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        OperationCanceledException exception = await Assert.ThrowsAsync<OperationCanceledException>(() => connection.OpenAsync(cancellation.Token).AsTask());
        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Notices_when_the_adapter_is_turned_off()
    {
        using NetworkAdapter network = new(CreateAdapter());
        await using ObdClient client = await ObdClient.ConnectAsync(new TcpConnection(Host, network.Port));

        network.Disconnect();

        ObdException exception = await Assert.ThrowsExactlyAsync<ObdException>(() => client.QueryAsync(Pids.VehicleSpeed));
        Assert.AreEqual(ObdError.ConnectionLost, exception.Error);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Sends_small_commands_right_away(bool isAsync)
    {
        using NetworkAdapter network = new(CreateAdapter());
        await using Stream stream = await Open(new TcpConnection(Host, network.Port), isAsync);

        Assert.IsTrue(((NetworkStream)stream).Socket.NoDelay);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Does_not_wait_for_minutes_after_the_connection_was_lost(bool isAsync)
    {
        using NetworkAdapter network = new(CreateAdapter());
        await using Stream stream = await Open(new TcpConnection(Host, network.Port), isAsync);

        byte[] value = new byte[sizeof(int)];
        ((NetworkStream)stream).Socket.GetRawSocketOption(6, 18, value);
        Assert.AreEqual(20_000, BitConverter.ToInt32(value));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Closing_ends_a_waiting_read()
    {
        using NetworkAdapter network = new(CreateAdapter());
        Stream stream = await Open(new TcpConnection(Host, network.Port), true);
        Task<int> read = RunOnOwnThread(() => stream.Read(new byte[1]));
        await Task.Delay(100);
        Assert.IsFalse(read.IsCompleted);

        await stream.DisposeAsync();
        await AssertEnds(read);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Closing_ends_a_hanging_write()
    {
        // Accepts the connection, but never reads anything.
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        Stream stream = await Open(new TcpConnection(Host, ((IPEndPoint)listener.LocalEndpoint).Port), true);

        int count = 0;
        Task<int> write = RunOnOwnThread<int>(() =>
        {
            byte[] data = new byte[1024 * 1024];
            while (true)
            {
                stream.Write(data);
                Interlocked.Increment(ref count);
            }
        });

        // It hangs as soon as nothing has been accepted for a moment.
        int lastCount;
        do
        {
            lastCount = Volatile.Read(ref count);
            await Task.Delay(300);
        } while (lastCount != Volatile.Read(ref count));
        Assert.IsFalse(write.IsCompleted);

        await stream.DisposeAsync();
        await AssertEnds(write);
    }

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        adapter.Respond("0120", "NO DATA");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        return adapter;
    }

    private static Task<ObdClient> Connect(ObdConnection connection, bool isAsync)
        => isAsync ? ObdClient.ConnectAsync(connection) : RunOnOwnThread(() => ObdClient.Connect(connection));

    private static Task<Stream> Open(ObdConnection connection, bool isAsync)
        => isAsync ? connection.OpenAsync(CancellationToken.None).AsTask() : RunOnOwnThread(connection.Open);

    private static Task<T> RunOnOwnThread<T>(Func<T> action)
        => Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static async Task WaitUntil(Func<bool> condition)
    {
        while (!condition())
            await Task.Delay(10);
    }

    // Reading can also end with 0 bytes.
    private static async Task AssertEnds(Task<int> task)
    {
        await ((Task)task).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (task.IsFaulted)
            Assert.IsTrue(task.Exception.InnerException is IOException or ObjectDisposedException, $"{task.Exception.InnerException}");
        else
            Assert.AreEqual(0, await task);
    }

    #endregion
}