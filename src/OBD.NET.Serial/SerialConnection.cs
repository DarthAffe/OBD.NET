using System;
using System.IO;
using System.IO.Ports;
using OBD.NET.Connections;

namespace OBD.NET.Serial;

/// <summary>
/// Connects to an adapter through a serial port. This includes USB adapters and Bluetooth adapters that are paired with the computer and have a port there.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SerialPort.GetPortNames"/> lists the ports of the computer.
/// </para>
/// <para>
/// If the port can't be opened, connecting fails with the exception of <see cref="SerialPort.Open"/>. On Windows, this is an <see cref="UnauthorizedAccessException"/> if another app uses the port or
/// if the user is not allowed to, an <see cref="ArgumentException"/> if the name is not the one of a serial port, and otherwise an <see cref="IOException"/>.
/// On Linux and macOS, it is nearly always an <see cref="UnauthorizedAccessException"/>, even if there is no such port. Its inner exception contains the real reason.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using ObdClient client = ObdClient.Connect(new SerialConnection("COM3"));
/// </code>
/// </example>
public sealed class SerialConnection : ObdConnection
{
    #region Constants

    private const int DefaultBaudRate = 38400;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the name of the port.
    /// </summary>
    public string PortName { get; }

    /// <summary>
    /// Gets the speed of the port in bits per second.
    /// </summary>
    public int BaudRate { get; }

    /// <inheritdoc />
    public override string Name => PortName;

    #endregion

    #region Constructors

    /// <summary>
    /// Describes the connection. The port is not opened yet.
    /// </summary>
    /// <param name="portName">The name of the port, for example <c>COM3</c> on Windows or <c>/dev/ttyUSB0</c> on Linux.</param>
    /// <param name="baudRate">
    /// The speed of the port in bits per second. It has to match the one of the adapter, otherwise the adapter seems not to respond. The default of 38400 is the one of the ELM327.
    /// Some USB adapters use 115200 instead. Bluetooth adapters ignore it.
    /// </param>
    public SerialConnection(string portName, int baudRate = DefaultBaudRate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(portName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(baudRate);

        this.PortName = portName;
        this.BaudRate = baudRate;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override Stream Open()
    {
        // The RTS line stays off, because it would interrupt an adapter that is wired to react to it.
        SerialPort port = new(PortName, BaudRate, Parity.None, 8, StopBits.One);
        port.Open();

        try
        {
            // Some USB adapters only send data if this line shows that an app is connected.
            port.DtrEnable = true;
        }
        catch
        {
            // Virtual ports may not have this line. If the port itself doesn't work, reading from it reports that.
        }

        return new SerialPortStream(port.BaseStream, port.DiscardOutBuffer);
    }

    #endregion
}