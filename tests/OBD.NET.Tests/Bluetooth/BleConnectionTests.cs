using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Bluetooth;

namespace OBD.NET.Tests.Bluetooth;

/// <summary>
/// Tests the parts that work without a Bluetooth device. The tests use the build without the support for a certain system.
/// </summary>
[TestClass]
public class BleConnectionTests
{
    #region Constants

    private const string Address = "00:04:3E:12:34:FA";

    #endregion

    #region Methods

    [TestMethod]
    [DataRow("00:04:3E:12:34:FA")]
    [DataRow("00-04-3e-12-34-fa")]
    [DataRow("00043E1234FA")]
    public void Accepts_the_usual_ways_to_write_an_address(string id)
    {
        BleConnection connection = new(id);

        Assert.AreEqual(Address, connection.Id);
        Assert.AreEqual(Address, connection.Name);
        Assert.IsNull(connection.Profile);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("OBDLink CX")]
    [DataRow("00:04:3E:12:34")]
    public void Refuses_something_else(string? id)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new BleConnection(id!));
        Assert.AreEqual("id", exception.ParamName);
    }

    [TestMethod]
    public void Keeps_the_name_and_the_profile()
    {
        BleSerialProfile profile = new(0xFFF0, 0xFFF1, 0xFFF2);
        BleConnection connection = new(Address, "OBDLink CX", profile);

        Assert.AreEqual("OBDLink CX", connection.Name);
        Assert.AreSame(profile, connection.Profile);
        Assert.AreEqual(Address, new BleConnection(Address, " ").Name);
    }

    [TestMethod]
    public void Converts_short_ids()
    {
        BleSerialProfile profile = new(0x18F0, 0x2AF0, 0x2AF1);

        Assert.AreEqual(new Guid("000018F0-0000-1000-8000-00805F9B34FB"), profile.Service);
        Assert.AreEqual(new Guid("00002AF0-0000-1000-8000-00805F9B34FB"), profile.Notify);
        Assert.AreEqual(new Guid("00002AF1-0000-1000-8000-00805F9B34FB"), profile.Write);
    }

    [TestMethod]
    [DataRow("FFF0", "0000FFF0-0000-1000-8000-00805F9B34FB")]
    [DataRow("1234FFF0", "1234FFF0-0000-1000-8000-00805F9B34FB")]
    [DataRow("6E400001-B5A3-F393-E0A9-E50E24DCCA9E", "6E400001-B5A3-F393-E0A9-E50E24DCCA9E")]
    public void Reads_shortened_ids(string id, string expected) => Assert.AreEqual(new Guid(expected), BleSerialProfile.ParseId(id));

    // The ids as the manufacturers or their users have published them.
    [TestMethod]
    [DataRow(0, "0000FFF0-0000-1000-8000-00805F9B34FB", "0000FFF1-0000-1000-8000-00805F9B34FB", "0000FFF2-0000-1000-8000-00805F9B34FB")]
    [DataRow(1, "000018F0-0000-1000-8000-00805F9B34FB", "00002AF0-0000-1000-8000-00805F9B34FB", "00002AF1-0000-1000-8000-00805F9B34FB")]
    [DataRow(2, "0000FFE0-0000-1000-8000-00805F9B34FB", "0000FFE1-0000-1000-8000-00805F9B34FB", "0000FFE1-0000-1000-8000-00805F9B34FB")]
    [DataRow(3, "6E400001-B5A3-F393-E0A9-E50E24DCCA9E", "6E400003-B5A3-F393-E0A9-E50E24DCCA9E", "6E400002-B5A3-F393-E0A9-E50E24DCCA9E")]
    public void Knows_the_ids_of_common_adapters(int index, string service, string notify, string write)
        => Assert.AreEqual(new BleSerialProfile(new Guid(service), new Guid(notify), new Guid(write)), BleSerialProfile.Known[index]);

    [TestMethod]
    public async Task Tells_what_is_needed_to_use_it()
    {
        BleConnection connection = new(Address);
        string expected = OperatingSystem.IsWindows() ? "net10.0-windows10.0.19041.0"
                          : OperatingSystem.IsMacOS() ? "net10.0-macos"
                          : "only supported on Windows, Android, iOS and macOS";

        Assert.Contains(expected, Assert.ThrowsExactly<PlatformNotSupportedException>(() => ObdClient.Connect(connection)).Message);
        Assert.Contains(expected, (await Assert.ThrowsExactlyAsync<PlatformNotSupportedException>(() => ObdClient.ConnectAsync(connection))).Message);
        Assert.Contains(expected, Assert.ThrowsExactly<PlatformNotSupportedException>(() => BleConnection.FindDevices(TimeSpan.FromSeconds(1))).Message);
        Assert.Contains(expected, (await Assert.ThrowsExactlyAsync<PlatformNotSupportedException>(() => BleConnection.FindDevicesAsync(TimeSpan.FromSeconds(1)))).Message);
    }

    [TestMethod]
    public async Task Checks_the_arguments_of_a_search()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BleConnection.FindDevices(TimeSpan.Zero));
        await Assert.ThrowsAsync<OperationCanceledException>(() => BleConnection.FindDevicesAsync(TimeSpan.FromSeconds(1), new CancellationToken(true)));
    }

    [TestMethod]
    public void Lists_the_most_likely_adapters_first()
    {
        BleScan scan = new();
        Assert.IsEmpty(scan.GetConnections());

        scan.Add("000000000001", "Headphones", [], -40);
        scan.Add("000000000002", "", [], -30);
        scan.Add("000000000003", null, [Guid.NewGuid(), BleSerialProfile.Known[1].Service], -90);
        scan.Add("000000000004", "Watch", [Guid.NewGuid()], -80);

        // This one sends its data in parts, and comes closer.
        scan.Add("000000000005", null, [BleSerialProfile.Known[0].Service], -95);
        scan.Add("000000000005", "OBDLink CX", [], -50);
        scan.Add("000000000005", null, [], -60);
        scan.Add("000000000004", null, [], -20);

        IReadOnlyList<BleConnection> connections = scan.GetConnections();
        string[] expected = ["OBDLink CX", "00:00:00:00:00:03", "Watch", "Headphones"];
        Assert.AreSequenceEqual(expected, connections.Select(x => x.Name));
        Assert.AreEqual("00:00:00:00:00:05", connections[0].Id);
    }

    #endregion
}