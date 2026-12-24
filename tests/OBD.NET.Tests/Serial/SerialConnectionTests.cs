using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Serial;

namespace OBD.NET.Tests.Serial;

[TestClass]
public class SerialConnectionTests
{
    #region Constants

    private const int Timeout = 10_000;

    #endregion

    #region Properties & Fields

    private static string MissingPort => OperatingSystem.IsWindows() ? "COM9999" : "/dev/ttyMissing";

    #endregion

    #region Methods

    [TestMethod]
    public void Uses_the_speed_of_the_ELM327_by_default()
    {
        SerialConnection connection = new("COM3");

        Assert.AreEqual("COM3", connection.PortName);
        Assert.AreEqual("COM3", connection.Name);
        Assert.AreEqual(38400, connection.BaudRate);
    }

    [TestMethod]
    public void Uses_another_speed()
        => Assert.AreEqual(115200, new SerialConnection("COM3", 115200).BaudRate);

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    public void Refuses_a_missing_name(string? portName)
        => Assert.Throws<ArgumentException>(() => new SerialConnection(portName!));

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void Refuses_an_impossible_speed(int baudRate)
        => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SerialConnection("COM3", baudRate));

    [TestMethod]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public async Task Fails_if_there_is_no_such_port()
    {
        SerialConnection connection = new(MissingPort);

        AssertIsMissing(Assert.Throws<Exception>(() => ObdClient.Connect(connection)));
        AssertIsMissing(await Assert.ThrowsAsync<Exception>(() => ObdClient.ConnectAsync(connection)));
    }

    // Other systems than Windows only tell the reason in the inner exception.
    private static void AssertIsMissing(Exception exception)
    {
        if (OperatingSystem.IsWindows())
            Assert.IsInstanceOfType<IOException>(exception);
        else
            Assert.IsInstanceOfType<IOException>(Assert.IsInstanceOfType<UnauthorizedAccessException>(exception).InnerException);
    }

    // Only Windows has fixed names for serial ports.
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [Timeout(Timeout, CooperativeCancellation = false)]
    public void Fails_if_it_is_not_a_serial_port()
        => Assert.Throws<ArgumentException>(() => ObdClient.Connect(new SerialConnection("LPT1")));

    #endregion
}