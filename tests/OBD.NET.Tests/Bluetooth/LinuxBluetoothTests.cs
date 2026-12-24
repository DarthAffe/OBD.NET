using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Bluetooth;
using OBD.NET.Commands;
using OBD.NET.Connections;
using OBD.NET.Simulation;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests.Bluetooth;

/// <summary>
/// Most of these need Linux, but no Bluetooth: the socket is created like the one for Bluetooth, but uses the network.
/// </summary>
[TestClass]
public class LinuxBluetoothTests
{
    #region Constants

    private const int Timeout = 20_000;
    private const ulong Address = 0x00043E1234FA;

    #endregion

    #region Methods

    [TestMethod]
    public void Describes_the_serial_port_like_Linux_expects_it()
        => AssertData("1F00" + "FA34123E0400" + "07" + "00", LinuxEndPoint.ForSerialPort(Address, 7));

    [TestMethod]
    public void Describes_the_service_discovery_like_Linux_expects_it()
        => AssertData("1F00" + "0100" + "FA34123E0400" + "0000" + "00" + "00", LinuxEndPoint.ForServiceDiscovery(Address));

    // Without a Bluetooth adapter the system refuses this, which shows that it accepts the calls. With one, nobody has this address.
    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [Timeout(60_000, CooperativeCancellation = false)]
    public void Fails_with_the_error_of_the_system()
    {
        ObdConnection connection = new BluetoothConnection("02:00:00:00:00:01");
        SocketException exception = Assert.ThrowsExactly<SocketException>(() => connection.Open());

        Assert.IsTrue(exception.SocketErrorCode is SocketError.AddressFamilyNotSupported or SocketError.HostUnreachable or SocketError.HostDown or SocketError.NetworkDown, exception.ToString());
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Works_with_the_client()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        adapter.Respond("0120", "NO DATA");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        using NetworkAdapter network = new(adapter, 0);

        using ObdClient client = ObdClient.Connect(new SocketConnection(network.Port));

        Assert.AreEqual(50, client.Query(Pids.VehicleSpeed).Value.KilometersPerHour);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Closing_the_stream_ends_a_waiting_read()
    {
        using NetworkAdapter network = new(new SimulatedAdapter(), 0);
        Stream stream = new SocketConnection(network.Port).Open();

        Task<int> reading = Task.Factory.StartNew(() => stream.Read(new byte[1]), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        await Task.Delay(200);
        Assert.IsFalse(reading.IsCompleted);

        stream.Dispose();

        // Depending on what .NET does first, it throws or returns 0. The library accepts both.
        await ((Task)reading).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        Assert.IsTrue(reading.IsFaulted || (reading.Result == 0));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    public void Tells_that_the_system_has_no_support()
    {
        // No system has a family with this number.
        SocketException exception = Assert.ThrowsExactly<SocketException>(() => CreateSocket(250));
        Assert.AreEqual(SocketError.AddressFamilyNotSupported, exception.SocketErrorCode);
    }

    private static void AssertData(string expected, LinuxEndPoint endPoint)
    {
        SocketAddress address = endPoint.Serialize();

        Assert.AreEqual(expected.Length / 2, address.Size);
        Assert.AreEqual(expected, Convert.ToHexString(address.Buffer.Span[..address.Size]));
        Assert.AreEqual("00043E1234FA", endPoint.ToString());
    }

    private static Socket CreateSocket(int family)
        => OperatingSystem.IsLinux() ? LinuxBluetooth.CreateSocket(family, 1, 0) : throw new PlatformNotSupportedException();

    #endregion

    #region Data

    private sealed class SocketConnection(int port) : ObdConnection
    {
        public override string Name => "Bluetooth";

        // On Linux, 2 is the family of IPv4.
        protected internal override Stream Open()
            => BluetoothSocket.Connect(CreateSocket(2), new IPEndPoint(IPAddress.Loopback, port), TimeSpan.FromSeconds(10));
    }

    #endregion
}