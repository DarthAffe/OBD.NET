using System;
using System.Collections.Generic;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using OBD.NET.Connections;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Connects to an adapter through classic Bluetooth. No serial port is needed for this.
/// </summary>
/// <remarks>
/// <para>
/// This works on Windows, Linux and Android. Other systems throw a <see cref="PlatformNotSupportedException"/>. Adapters that only support Bluetooth Low Energy can't be used.
/// </para>
/// <para>
/// The adapter has to be paired in the settings of the system first. On Windows and Android, <see cref="GetPairedDevices"/> lists the ones that are. On Linux, the command <c>bluetoothctl devices</c> shows their addresses.
/// </para>
/// <para>
/// If the adapter can't be reached, connecting usually fails with a <see cref="SocketException"/> after about 5 seconds (12 on Android), and after 30 seconds at the latest.
/// If Bluetooth is turned off, its error is <see cref="SocketError.NetworkDown"/> on Windows and Android, and <see cref="SocketError.HostUnreachable"/> on Linux.
/// </para>
/// <para>
/// On Android, the app needs a permission, otherwise the error is <see cref="SocketError.AccessDenied"/>. For Android 12 and newer, declare <c>android.permission.BLUETOOTH_CONNECT</c> in the manifest
/// and also ask the user for it while the app is running. For older versions, declaring <c>android.permission.BLUETOOTH</c> is enough.
/// Connect with <see cref="ObdClient.ConnectAsync"/> there, so that the app doesn't freeze in the meantime, and not while the app is searching for Bluetooth devices.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// BluetoothConnection adapter = BluetoothConnection.GetPairedDevices().First(x => x.Name.Contains("OBDLink"));
/// using ObdClient client = ObdClient.Connect(adapter);
/// </code>
/// </example>
public sealed class BluetoothConnection : ObdConnection
{
    #region Constants

    private const int AddressLength = 6;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the Bluetooth address of the adapter, for example <c>00:04:3E:12:34:56</c>. It never changes, so an app can store it to find the adapter again.
    /// </summary>
    public string Address { get; }

    /// <summary>
    /// Gets the name of the adapter, or its address if the name is not known.
    /// </summary>
    public override string Name { get; }

    /// <summary>
    /// Gets the address as a number, like the systems use it.
    /// </summary>
    internal ulong AddressValue { get; }

    /// <summary>
    /// Gets how long the adapter may take to accept the connection. The systems give up earlier if the adapter is not in range.
    /// </summary>
    internal TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(30);

    #endregion

    #region Constructors

    /// <summary>
    /// Describes the connection. It is not opened yet.
    /// </summary>
    /// <param name="address">The Bluetooth address of the adapter, for example <c>00:04:3E:12:34:56</c>.</param>
    /// <param name="name">The name to show for the adapter. It doesn't have to match the real one.</param>
    /// <exception cref="ArgumentException">The <paramref name="address"/> is not a Bluetooth address.</exception>
    public BluetoothConnection(string address, string? name = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        if (!PhysicalAddress.TryParse(address, out PhysicalAddress? parsed) || (parsed.GetAddressBytes() is not { Length: AddressLength } bytes))
            throw new ArgumentException($"'{address}' is not a Bluetooth address. It has to look like 00:04:3E:12:34:56.", nameof(address));

        foreach (byte part in bytes)
            this.AddressValue = (this.AddressValue << 8) | part;

        this.Address = BitConverter.ToString(bytes).Replace('-', ':');
        this.Name = string.IsNullOrWhiteSpace(name) ? this.Address : name;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Lists the devices that are paired with this one. This only works on Windows and Android. It can include other devices than adapters, such as headphones, and devices that are not in range.
    /// </summary>
    /// <returns>A connection for each device. This is empty if there are none or if Bluetooth is turned off.</returns>
    /// <exception cref="PlatformNotSupportedException">This system is not supported.</exception>
    /// <exception cref="SocketException">The app has no permission to use Bluetooth. This only happens on Android.</exception>
    public static IReadOnlyList<BluetoothConnection> GetPairedDevices()
    {
#if ANDROID
        return AndroidBluetooth.GetPairedDevices();
#else
        if (OperatingSystem.IsWindows())
            return WindowsBluetooth.GetPairedDevices();

        throw new PlatformNotSupportedException("Listing the paired Bluetooth devices is currently only supported on Windows and Android.");
#endif
    }

    /// <inheritdoc />
    protected override Stream Open()
    {
#if ANDROID
        return AndroidBluetooth.Connect(Address, ConnectTimeout);
#else
        if (OperatingSystem.IsWindows())
            return WindowsBluetooth.Connect(AddressValue, ConnectTimeout);

        if (OperatingSystem.IsLinux())
            return LinuxBluetooth.Connect(AddressValue, ConnectTimeout);

        throw new PlatformNotSupportedException("Bluetooth is currently only supported on Windows, Linux and Android.");
#endif
    }

    #endregion
}