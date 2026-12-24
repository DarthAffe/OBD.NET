using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Connections;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Connects to an adapter through Bluetooth Low Energy (BLE), for example an OBDLink CX. This is experimental: it was never tried with a real adapter.
/// </summary>
/// <remarks>
/// <para>
/// This currently works on Windows, Android, iOS and macOS. Everything else throws a <see cref="PlatformNotSupportedException"/>.
/// </para>
/// <para>
/// Windows: the app has to target <c>net10.0-windows10.0.19041.0</c> or newer. Packaged apps also need the capability <c>bluetooth</c>.
/// </para>
/// <para>
/// Android: since version 12, the app needs the permissions <c>BLUETOOTH_SCAN</c> and <c>BLUETOOTH_CONNECT</c> and has to ask the user for them.
/// Older versions need <c>BLUETOOTH</c>, <c>BLUETOOTH_ADMIN</c> and <c>ACCESS_FINE_LOCATION</c>. The app has to ask for the last one, and the location has to be turned on in the settings.
/// If something of this is missing, the error is <see cref="SocketError.AccessDenied"/>.
/// </para>
/// <para>
/// iOS and macOS: the app has to target <c>net10.0-ios</c>, <c>net10.0-maccatalyst</c> or <c>net10.0-macos</c>, and its <c>Info.plist</c> needs the key <c>NSBluetoothAlwaysUsageDescription</c> with a text that tells the user why.
/// The system asks the user when this is used for the first time. Without the key or the permission, the error is <see cref="SocketError.AccessDenied"/>. Mac apps with a sandbox also need the entitlement <c>com.apple.security.device.bluetooth</c>.
/// </para>
/// <para>
/// Most adapters don't have to be paired. If one does, connecting fails with a <see cref="SocketException"/> with the error <see cref="SocketError.AccessDenied"/>. Pair it in the settings of the system then.
/// An OBDLink CX only allows that in the first 5 minutes after it was plugged in.
/// </para>
/// <para>
/// An adapter can usually only be connected to one device at a time, and it can't be found by others in the meantime.
/// If it is not found within 10 seconds, connecting fails with the error <see cref="SocketError.HostDown"/>. All other steps end after 30 seconds at the latest, with the error <see cref="SocketError.TimedOut"/>.
/// If Bluetooth is turned off, the error is <see cref="SocketError.NetworkDown"/>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// IReadOnlyList&lt;BleConnection&gt; devices = await BleConnection.FindDevicesAsync(TimeSpan.FromSeconds(5));
/// await using ObdClient client = await ObdClient.ConnectAsync(devices.First(x => x.Name.Contains("OBD")));
/// </code>
/// </example>
[Experimental(DiagnosticId)]
public sealed class BleConnection : ObdConnection
{
    #region Constants

    internal const string DiagnosticId = "OBDNET001";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the id of the adapter. On Windows and Android, this is its Bluetooth address, for example <c>00:04:3E:12:34:56</c>. An app can store it to find the adapter again, but it can't be used on another kind of system.
    /// iOS and macOS hide the address and choose an id of their own, for example <c>5B1C0E3A-6F4D-4C8E-9A57-2D0F6B8E1C34</c>. It is only known on the device that has found the adapter.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the name of the adapter, or its id if the name is not known.
    /// </summary>
    public override string Name { get; }

    /// <summary>
    /// Gets how the adapter offers its serial port, or <see langword="null"/> to try the known ways.
    /// </summary>
    public BleSerialProfile? Profile { get; }

    /// <summary>
    /// Gets how long it may take to find the adapter and to connect to it.
    /// </summary>
    internal TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(30);

    #endregion

    #region Constructors

    /// <summary>
    /// Describes the connection. It is not opened yet.
    /// </summary>
    /// <param name="id">The id of the adapter, as <see cref="Id"/> describes it.</param>
    /// <param name="name">The name to show for the adapter. It doesn't have to match the real one.</param>
    /// <param name="profile">How the adapter offers its serial port. This is only needed for adapters that are not known. Without it, connecting to them fails with the error <see cref="SocketError.ConnectionRefused"/>.</param>
    /// <exception cref="ArgumentException">The <paramref name="id"/> is not valid.</exception>
    public BleConnection(string id, string? name = null, BleSerialProfile? profile = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

#if APPLE
        if (Guid.TryParse(id, out Guid guid))
            this.Id = guid.ToString().ToUpperInvariant();
        else
            throw new ArgumentException($"'{id}' is not the id of a Bluetooth device. On iOS and macOS, it has to look like 5B1C0E3A-6F4D-4C8E-9A57-2D0F6B8E1C34. Addresses can't be used there.", nameof(id));
#else
        if (BluetoothAddress.TryParse(id, out ulong address))
            this.Id = BluetoothAddress.Format(address);
        else
            throw new ArgumentException($"'{id}' is not the id of a Bluetooth device. It has to look like 00:04:3E:12:34:56.", nameof(id));
#endif

        this.Name = string.IsNullOrWhiteSpace(name) ? this.Id : name;
        this.Profile = profile;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Searches for devices nearby. The most likely adapters come first, but the list can include any other kind of device, so let the user choose. Devices without a name are left out if they don't look like an adapter.
    /// </summary>
    /// <param name="duration">How long to search. A few seconds are usually enough.</param>
    /// <returns>A connection for each device. This is empty if there are none.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The <paramref name="duration"/> is not positive.</exception>
    /// <exception cref="PlatformNotSupportedException">This system is not supported.</exception>
    /// <exception cref="SocketException">Searching is not possible. The error is <see cref="SocketError.NetworkDown"/> if Bluetooth is turned off, and <see cref="SocketError.AddressFamilyNotSupported"/> if there is no Bluetooth Low Energy.</exception>
    public static IReadOnlyList<BleConnection> FindDevices(TimeSpan duration) => Task.Run(() => FindDevicesAsync(duration)).GetAwaiter().GetResult();

    /// <summary>
    /// Searches for devices nearby without blocking the caller. The most likely adapters come first, but the list can include any other kind of device, so let the user choose. Devices without a name are left out if they don't look like an adapter.
    /// </summary>
    /// <param name="duration">How long to search. A few seconds are usually enough.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>A connection for each device. This is empty if there are none.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The <paramref name="duration"/> is not positive.</exception>
    /// <exception cref="PlatformNotSupportedException">This system is not supported.</exception>
    /// <exception cref="SocketException">Searching is not possible. The error is <see cref="SocketError.NetworkDown"/> if Bluetooth is turned off, and <see cref="SocketError.AddressFamilyNotSupported"/> if there is no Bluetooth Low Energy.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public static async Task<IReadOnlyList<BleConnection>> FindDevicesAsync(TimeSpan duration, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        cancellationToken.ThrowIfCancellationRequested();

#if WINDOWS
        BleScan scan = new();
        await WindowsBle.ScanAsync(scan, duration, cancellationToken).ConfigureAwait(false);
        return scan.GetConnections();
#elif ANDROID
        BleScan scan = new();
        await AndroidBle.ScanAsync(scan, duration, cancellationToken).ConfigureAwait(false);
        return scan.GetConnections();
#elif APPLE
        BleScan scan = new();
        await AppleBle.ScanAsync(scan, duration, cancellationToken).ConfigureAwait(false);
        return scan.GetConnections();
#else
        await Task.CompletedTask.ConfigureAwait(false);
        throw CreateNotSupported();
#endif
    }

    /// <inheritdoc />
    protected override Stream Open() => Task.Run(() => OpenAsync(CancellationToken.None).AsTask()).GetAwaiter().GetResult();

    /// <inheritdoc />
    protected override async ValueTask<Stream> OpenAsync(CancellationToken cancellationToken)
        => await BleStream.OpenAsync(ConnectAsync, Profile, ConnectTimeout, cancellationToken).ConfigureAwait(false);

    private Task<BleDevice> ConnectAsync(CancellationToken cancellationToken)
    {
#if WINDOWS
        return WindowsBle.ConnectAsync(Id, cancellationToken);
#elif ANDROID
        return AndroidBle.ConnectAsync(Id, cancellationToken);
#elif APPLE
        return AppleBle.ConnectAsync(Id, cancellationToken);
#else
        throw CreateNotSupported();
#endif
    }

#if !WINDOWS && !ANDROID && !APPLE
    private static PlatformNotSupportedException CreateNotSupported()
    {
        if (OperatingSystem.IsWindows())
            return new PlatformNotSupportedException("To use Bluetooth Low Energy on Windows, the app has to target net10.0-windows10.0.19041.0 or newer.");

        if (OperatingSystem.IsMacOS())
            return new PlatformNotSupportedException("To use Bluetooth Low Energy on macOS, the app has to target net10.0-macos, net10.0-maccatalyst or newer.");

        return new PlatformNotSupportedException("Bluetooth Low Energy is currently only supported on Windows, Android, iOS and macOS.");
    }
#endif

    #endregion
}