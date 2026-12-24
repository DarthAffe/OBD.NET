using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Simulation;
using OBD.NET.Tcp;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// All tests let the system choose the port, because several of them can run at the same time.
/// </summary>
[TestClass]
public class NetworkAdapterTests
{
    #region Constants

    private const int Timeout = 20_000;
    private const string Host = "127.0.0.1";

    #endregion

    #region Methods

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Can_be_used_again_after_each_connection()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using NetworkAdapter network = new(adapter, 0);

        for (byte i = 1; i <= 3; i++)
        {
            adapter.Ecus[0].Values[0x0D] = [i];
            using ObdClient client = ObdClient.Connect(new TcpConnection(Host, network.Port));
            Assert.AreEqual(i, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        }
    }

    // The client has not sent anything, so only the network can tell it.
    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public void Tells_a_waiting_client_that_the_connection_has_ended(bool hasError)
    {
        SimulatedAdapter adapter = CreateAdapter();
        using NetworkAdapter network = new(adapter, 0);

        for (int i = 0; i < 2; i++)
        {
            using TcpClient client = Connect(network);
            Request(client, "ATI\r");

            // Any exception is possible, also one that has nothing to do with connections.
            adapter.Disconnect(hasError ? new NotSupportedException("Test") : null);
            Assert.AreEqual(0, client.GetStream().Read(new byte[1]));
        }
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Refuses_a_connection_while_the_adapter_is_used_directly()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using NetworkAdapter network = new(adapter, 0);

        using (ObdClient direct = ObdClient.Connect(adapter))
        {
            using TcpClient refused = Connect(network);
            Assert.AreEqual(0, refused.GetStream().Read(new byte[1]));
            Assert.AreEqual(50, direct.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
        }

        using ObdClient client = ObdClient.Connect(new TcpConnection(Host, network.Port));
        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void The_next_connection_waits_for_the_previous_one()
    {
        using NetworkAdapter network = new(CreateAdapter(), 0);
        using TcpClient second = new();

        using (TcpClient first = Connect(network))
        {
            Request(first, "ATE0\r");
            second.Connect(Host, network.Port);
            second.GetStream().Write("ATE0\r"u8);
            Assert.AreEqual("12.6V\r\r>", Request(first, "ATRV\r"));
            Assert.AreEqual(0, second.Available);
        }

        Assert.AreNotEqual(0, second.GetStream().Read(new byte[1]));
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    [DataRow(false)]
    [DataRow(true)]
    public void Frees_everything_when_disposed(bool isConnected)
    {
        SimulatedAdapter adapter = CreateAdapter();
        NetworkAdapter network = new(adapter, 0);
        using TcpClient? client = isConnected ? Connect(network) : null;
        if (client != null)
            Request(client, "ATI\r");

        network.Dispose();
        network.Dispose();

        Assert.IsFalse(adapter.IsOpen);
        Assert.IsFalse(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x => x.Port == network.Port));

        using NetworkAdapter next = new(adapter, network.Port);
        Assert.AreEqual(network.Port, next.Port);
    }

    [TestMethod]
    public void Is_only_reachable_from_this_computer()
    {
        using NetworkAdapter network = new(CreateAdapter(), 0);

        IPEndPoint[] listeners = [.. IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(x => x.Port == network.Port)];
        Assert.AreEqual(IPAddress.Loopback, Assert.ContainsSingle(listeners).Address);
    }

    // The port itself could be in use, so it is not opened here.
    [TestMethod]
    public void Uses_the_same_default_port_as_the_connection()
        => Assert.AreEqual(new TcpConnection(Host).Port, typeof(NetworkAdapter).GetConstructors().Single().GetParameters()[1].DefaultValue);

    [TestMethod]
    public void Refuses_wrong_parameters()
    {
        using NetworkAdapter network = new(CreateAdapter(), 0);

        Assert.AreEqual(SocketError.AddressAlreadyInUse, Assert.ThrowsExactly<SocketException>(() => new NetworkAdapter(CreateAdapter(), network.Port)).SocketErrorCode);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new NetworkAdapter(CreateAdapter(), -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new NetworkAdapter(CreateAdapter(), 65536));
        Assert.ThrowsExactly<ArgumentNullException>(() => new NetworkAdapter(null!));
    }

    private static SimulatedAdapter CreateAdapter() => new() { Ecus = { new SimulatedEcu(0x7E8) { Values = { [0x0D] = [50] } } } };

    private static TcpClient Connect(NetworkAdapter network)
    {
        TcpClient client = new();
        client.Connect(Host, network.Port);
        return client;
    }

    private static string Request(TcpClient client, string command)
    {
        using StreamReader reader = new(client.GetStream(), leaveOpen: true);
        client.GetStream().Write([.. command.Select(x => (byte)x)]);

        string answer = "";
        while (!answer.EndsWith('>'))
        {
            int character = reader.Read();
            Assert.AreNotEqual(-1, character);
            answer += (char)character;
        }

        return answer;
    }

    #endregion
}