using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Bluetooth;
using OBD.NET.Commands;
using OBD.NET.Connections;
using OBD.NET.Tests.Simulation;

namespace OBD.NET.Tests.Bluetooth;

/// <summary>
/// Tests the parts that work without a Bluetooth device. Connecting is tested with a network socket, which behaves the same for .NET.
/// </summary>
[TestClass]
public class BluetoothConnectionTests
{
    #region Constants

    private const int Timeout = 20_000;
    private const string Address = "00:04:3E:12:34:FA";

    // Different values for each byte, so that a wrong order is noticed.
    private const ulong AddressValue = 0x00043E1234FA;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow("00:04:3E:12:34:FA")]
    [DataRow("00:04:3e:12:34:fa")]
    [DataRow("00-04-3E-12-34-FA")]
    [DataRow("00043E1234FA")]
    public void Accepts_the_usual_ways_to_write_an_address(string address)
    {
        BluetoothConnection connection = new(address);

        Assert.AreEqual(Address, connection.Address);
        Assert.AreEqual(AddressValue, connection.AddressValue);
        Assert.AreEqual(Address, connection.Name);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("COM3")]
    [DataRow("00:04:3E:12:34")]
    [DataRow("00:04:3E:12:34:56:78:9A")]
    [DataRow("00043E123456789A")]
    [DataRow("00:04:3E:12:34:GG")]
    public void Refuses_something_else(string? address)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new BluetoothConnection(address!));
        Assert.AreEqual("address", exception.ParamName);
    }

    [TestMethod]
    [DataRow("OBDLink MX", "OBDLink MX")]
    [DataRow("", Address)]
    [DataRow(null, Address)]
    public void Shows_the_name_if_there_is_one(string? name, string expected)
        => Assert.AreEqual(expected, new BluetoothConnection(Address, name).Name);

    // .NET refuses this kind of address on other systems.
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void Describes_the_serial_port_service_like_Windows_expects_it()
    {
        SocketAddress address = new RfcommEndPoint(AddressValue).Serialize();

        // The family, the address and the service, all with the lowest byte first, and then the channel.
        Assert.AreEqual(30, address.Size);
        Assert.AreEqual("2000" + "FA34123E04000000" + "0111000000000010800000805F9B34FB" + "00000000", Convert.ToHexString(address.Buffer.Span[..address.Size]));
    }

    [TestMethod]
    public void Uses_the_data_types_of_Windows()
    {
        // The sizes and positions are those of the Windows SDK for 64 bit.
        Assert.AreEqual(40, Marshal.SizeOf<WindowsBluetooth.SearchParameters>());
        Assert.AreEqual(4, (int)Marshal.OffsetOf<WindowsBluetooth.SearchParameters>(nameof(WindowsBluetooth.SearchParameters.ReturnAuthenticated)));
        Assert.AreEqual(560, Marshal.SizeOf<WindowsBluetooth.DeviceInformation>());
        Assert.AreEqual(8, (int)Marshal.OffsetOf<WindowsBluetooth.DeviceInformation>(nameof(WindowsBluetooth.DeviceInformation.Address)));
        Assert.AreEqual(64, (int)Marshal.OffsetOf<WindowsBluetooth.DeviceInformation>(nameof(WindowsBluetooth.DeviceInformation.Name)));
    }

    [TestMethod]
    [DataRow("OBDLink MX\0rest of an older name", "OBDLink MX")]
    [DataRow("\0", Address)]
    public void Reads_a_paired_device(string name, string expected)
    {
        BluetoothConnection connection = WindowsBluetooth.ToConnection(CreateDevice(name));

        Assert.AreEqual(Address, connection.Address);
        Assert.AreEqual(expected, connection.Name);
    }

    [TestMethod]
    public void Reads_a_name_that_uses_all_characters()
    {
        string name = new('x', 248);
        Assert.AreEqual(name, WindowsBluetooth.ToConnection(CreateDevice(name)).Name);
    }

    // There may be no Bluetooth or no paired device, so this only shows that Windows accepts the call.
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void Lists_the_paired_devices()
    {
        foreach (BluetoothConnection device in BluetoothConnection.GetPairedDevices())
            Assert.AreEqual(17, device.Address.Length);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows | OperatingSystems.Linux)]
    public void Tells_that_other_systems_are_not_supported()
    {
        ObdConnection connection = new BluetoothConnection(Address);
        Assert.ThrowsExactly<PlatformNotSupportedException>(() => connection.Open());
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Tells_that_other_systems_can_not_list_the_devices()
        => Assert.ThrowsExactly<PlatformNotSupportedException>(() => BluetoothConnection.GetPairedDevices());

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Works_with_the_client()
    {
        SimulatedAdapter adapter = CreateAdapter();
        using NetworkAdapter network = new(adapter);

        await using ObdClient client = await ObdClient.ConnectAsync(new SocketConnection(network.Port));

        Assert.AreEqual(50, (await client.QueryAsync(Pids.VehicleSpeed)).Value.KilometersPerHour);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Closing_the_stream_ends_the_connection()
    {
        using NetworkAdapter network = new(CreateAdapter());
        Socket socket = CreateSocket();

        BluetoothSocket.Connect(socket, new IPEndPoint(IPAddress.Loopback, network.Port), TimeSpan.FromSeconds(10)).Dispose();

        Assert.IsTrue(socket.SafeHandle.IsClosed);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Fails_with_the_error_of_the_system()
    {
        // Reserves the port without listening to it.
        using Socket reserved = CreateSocket();
        reserved.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        Socket socket = CreateSocket();

        SocketException exception = Assert.ThrowsExactly<SocketException>(() => BluetoothSocket.Connect(socket, reserved.LocalEndPoint!, TimeSpan.FromSeconds(10)));

        Assert.AreEqual(SocketError.ConnectionRefused, exception.SocketErrorCode);
        Assert.IsTrue(socket.SafeHandle.IsClosed);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Gives_up_after_a_while()
    {
        using NetworkAdapter network = new(CreateAdapter());
        Socket socket = CreateSocket();

        SocketException exception = Assert.ThrowsExactly<SocketException>(() => BluetoothSocket.Connect(socket, new IPEndPoint(IPAddress.Loopback, network.Port), TimeSpan.Zero));

        Assert.AreEqual(SocketError.TimedOut, exception.SocketErrorCode);
        Assert.IsTrue(socket.SafeHandle.IsClosed);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Does_not_return_a_connection_that_was_closed_at_the_last_moment()
    {
        Socket socket = CreateSocket();

        SocketException exception = Assert.ThrowsExactly<SocketException>(() => BluetoothSocket.Run(socket, TimeSpan.FromMilliseconds(1), () =>
        {
            SpinWait.SpinUntil(() => socket.SafeHandle.IsClosed);
            return true;
        }));

        Assert.AreEqual(SocketError.TimedOut, exception.SocketErrorCode);
    }

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Gives_up_at_once_if_the_time_is_already_over()
    {
        using Socket socket = CreateSocket();
        SocketException exception = Assert.ThrowsExactly<SocketException>(() => BluetoothSocket.Run(socket, TimeSpan.FromSeconds(-5), () => true));
        Assert.AreEqual(SocketError.TimedOut, exception.SocketErrorCode);
    }

    private static WindowsBluetooth.DeviceInformation CreateDevice(string name)
    {
        WindowsBluetooth.DeviceInformation device = new() { Address = AddressValue };
        MemoryMarshal.Cast<char, ushort>(name.AsSpan()).CopyTo(device.Name);
        return device;
    }

    private static Socket CreateSocket() => new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

    private static SimulatedAdapter CreateAdapter()
    {
        SimulatedAdapter adapter = new();
        adapter.Respond("0100", "7E8 06 41 00 BE 3F A8 12");
        adapter.Respond("0120", "NO DATA");
        adapter.Respond("010D", "7E8 03 41 0D 32");
        return adapter;
    }

    #endregion

    #region Data

    private sealed class SocketConnection(int port) : ObdConnection
    {
        public override string Name => "Bluetooth";

        protected internal override Stream Open()
            => BluetoothSocket.Connect(CreateSocket(), new IPEndPoint(IPAddress.Loopback, port), TimeSpan.FromSeconds(10));
    }

    #endregion
}