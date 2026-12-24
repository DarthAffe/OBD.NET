using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;
using Windows.Foundation;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Uses the Bluetooth Low Energy of Windows. This is only part of the build for Windows.
/// </summary>
internal static class WindowsBle
{
    #region Constants

    // Devices usually send something at least every second.
    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(10);

    #endregion

    #region Methods

    /// <summary>
    /// Searches for devices until the time is over.
    /// </summary>
    public static async Task ScanAsync(BleScan scan, TimeSpan duration, CancellationToken cancellationToken)
    {
        await CheckBluetoothAsync().WaitAsync(cancellationToken).ConfigureAwait(false);

        // In this mode, Windows also asks the devices for their names.
        await WatchAsync(BluetoothLEScanningMode.Active, x =>
        {
            // Some devices hide their address, so nobody could connect to them.
            if (x.BluetoothAddress != 0)
                scan.Add(BluetoothAddress.Format(x.BluetoothAddress), x.Advertisement.LocalName, x.Advertisement.ServiceUuids, x.RawSignalStrengthInDBm);

            return false;
        }, duration, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Finds the device. Windows connects to it when it is asked for its services.
    /// </summary>
    public static async Task<BleDevice> ConnectAsync(string id, CancellationToken cancellationToken)
    {
        _ = BluetoothAddress.TryParse(id, out ulong address);

        await CheckBluetoothAsync().ConfigureAwait(false);

        BluetoothLEDevice device = await FindAsync(address, cancellationToken).ConfigureAwait(false)
                                   ?? throw new SocketException((int)SocketError.HostDown, "The Bluetooth device was not found. It may be out of range or connected to another device.");
        try
        {
            // This keeps the connection open while nothing is sent.
            GattSession session = await CallAsync(() => GattSession.FromDeviceIdAsync(device.BluetoothDeviceId)).ConfigureAwait(false);
            session.MaintainConnection = true;
            return new Device(device, session);
        }
        catch
        {
            device.Dispose();
            throw;
        }
    }

    private static async Task<BluetoothLEDevice?> FindAsync(ulong address, CancellationToken cancellationToken)
    {
        // Paired devices are always known. They may be connected to Windows already, and searching doesn't find them then.
        BluetoothLEDevice? known = await CallAsync(() => BluetoothLEDevice.FromBluetoothAddressAsync(address)).ConfigureAwait(false);
        if (known?.DeviceInformation.Pairing.IsPaired == true)
            return known;

        known?.Dispose();

        // Windows only finds the others if they were seen recently. Searching also tells the type of the address.
        BluetoothAddressType type = BluetoothAddressType.Unspecified;
        bool isFound = await WatchAsync(BluetoothLEScanningMode.Passive, x =>
        {
            if (x.BluetoothAddress != address)
                return false;

            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
                type = x.BluetoothAddressType;

            return true;
        }, SearchTimeout, cancellationToken).ConfigureAwait(false);

        if (!isFound)
            return null;

        return type == BluetoothAddressType.Unspecified
                   ? await CallAsync(() => BluetoothLEDevice.FromBluetoothAddressAsync(address)).ConfigureAwait(false)
                   : await CallAsync(() => BluetoothLEDevice.FromBluetoothAddressAsync(address, type)).ConfigureAwait(false);
    }

    /// <summary>
    /// Passes on everything the devices nearby send, until the time is over or the function returns <see langword="true"/>.
    /// </summary>
    /// <returns><see langword="true"/> if the function has ended this.</returns>
    private static async Task<bool> WatchAsync(BluetoothLEScanningMode mode, Func<BluetoothLEAdvertisementReceivedEventArgs, bool> onReceived, TimeSpan duration, CancellationToken cancellationToken)
    {
        TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

        BluetoothLEAdvertisementWatcher watcher = new() { ScanningMode = mode };
        watcher.Received += (_, e) =>
        {
            if (onReceived(e))
                finished.TrySetResult();
        };
        watcher.Stopped += (_, e) =>
        {
            if (e.Error != BluetoothError.Success)
                finished.TrySetException(CreateException(e.Error));
        };

        watcher.Start();
        try
        {
            await finished.Task.WaitAsync(duration, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            watcher.Stop();
        }
    }

    // The errors of the other calls don't tell that Bluetooth is turned off.
    private static async Task CheckBluetoothAsync()
    {
        BluetoothAdapter? adapter = await CallAsync(BluetoothAdapter.GetDefaultAsync).ConfigureAwait(false);
        if (adapter is not { IsLowEnergySupported: true, IsCentralRoleSupported: true })
            throw CreateException(BluetoothError.NotSupported);

        // This is missing if the app was built for another processor.
        Radio? radio = await CallAsync(adapter.GetRadioAsync).ConfigureAwait(false);
        if (radio is { State: not RadioState.On })
            throw CreateException(BluetoothError.RadioNotAvailable);
    }

    private static SocketException CreateException(BluetoothError error)
        => error switch
        {
            BluetoothError.RadioNotAvailable => new SocketException((int)SocketError.NetworkDown, "Bluetooth is turned off."),
            BluetoothError.NotSupported or BluetoothError.TransportNotSupported => new SocketException((int)SocketError.AddressFamilyNotSupported, "This computer has no Bluetooth Low Energy."),
            BluetoothError.DisabledByPolicy or BluetoothError.DisabledByUser or BluetoothError.ConsentRequired => new SocketException((int)SocketError.AccessDenied, "The app is not allowed to use Bluetooth."),
            _ => new SocketException((int)SocketError.SocketError, $"Bluetooth can't be used ({error}).")
        };

    private static async Task<T> CallAsync<T>(Func<IAsyncOperation<T>> call)
    {
        try
        {
            return await call().AsTask().ConfigureAwait(false);
        }
        catch (UnauthorizedAccessException)
        {
            throw new SocketException((int)SocketError.AccessDenied, "The app is not allowed to use Bluetooth.");
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or ObjectDisposedException))
        {
            // Windows has many different errors here, and none of them is documented.
            throw new SocketException((int)SocketError.SocketError, $"The Bluetooth device can't be used ({exception.Message}).");
        }
    }

    // Tells what went wrong while talking to a device.
    private static void Check(GattCommunicationStatus status, byte? error)
    {
        switch (status)
        {
            case GattCommunicationStatus.Success:
                return;

            case GattCommunicationStatus.Unreachable:
                throw new SocketException((int)SocketError.HostDown, "The Bluetooth device can't be reached.");

            case GattCommunicationStatus.AccessDenied:
                throw new SocketException((int)SocketError.AccessDenied, "Windows doesn't allow access to the Bluetooth device. Another app may be using it.");
        }

        if ((error == GattProtocolError.InsufficientAuthentication) || (error == GattProtocolError.InsufficientEncryption) || (error == GattProtocolError.InsufficientEncryptionKeySize))
            throw new SocketException((int)SocketError.AccessDenied, "The Bluetooth device has to be paired first.");

        throw new SocketException((int)SocketError.SocketError, $"The Bluetooth device has reported an error ({error}).");
    }

    #endregion

    #region Data

    private sealed class Device(BluetoothLEDevice device, GattSession session) : BleDevice
    {
        #region Constants

        // The part of each message that is not data.
        private const int WriteOverhead = 3;

        #endregion

        #region Properties & Fields

        // The connection only ends when all of these are disposed, too.
        private IReadOnlyList<GattDeviceService> _services = [];

        private GattCharacteristic? _input;
        private Action<byte[]>? _onReceived;
        private Action? _onLost;

        public override int MaxWriteLength => session.MaxPduSize - WriteOverhead;

        #endregion

        #region Methods

        public override async Task<IReadOnlyList<Guid>> GetServicesAsync()
        {
            GattDeviceServicesResult result = await CallAsync(() => device.GetGattServicesAsync(BluetoothCacheMode.Uncached)).ConfigureAwait(false);
            Check(result.Status, result.ProtocolError);

            _services = result.Services;
            return [.. _services.Select(x => x.Uuid)];
        }

        public override async Task<IReadOnlyList<BleCharacteristic>> GetCharacteristicsAsync(Guid service)
        {
            GattDeviceService source = _services.First(x => x.Uuid == service);
            GattCharacteristicsResult result = await CallAsync(() => source.GetCharacteristicsAsync(BluetoothCacheMode.Uncached)).ConfigureAwait(false);
            Check(result.Status, result.ProtocolError);

            return [.. result.Characteristics.Select(x => new BleCharacteristic(x.Uuid, ToFeatures(x.CharacteristicProperties), x))];
        }

        public override async Task SubscribeAsync(BleCharacteristic characteristic, Action<byte[]> onReceived, Action onLost)
        {
            _onReceived = onReceived;
            _onLost = onLost;

            // Windows stops passing on the data if nobody holds this anymore.
            _input = (GattCharacteristic)characteristic.Source!;
            _input.ValueChanged += OnValueChanged;

            GattClientCharacteristicConfigurationDescriptorValue value = characteristic.Features.HasFlag(BleFeatures.Notify)
                                                                             ? GattClientCharacteristicConfigurationDescriptorValue.Notify
                                                                             : GattClientCharacteristicConfigurationDescriptorValue.Indicate;
            GattWriteResult result = await CallAsync(() => _input.WriteClientCharacteristicConfigurationDescriptorWithResultAsync(value)).ConfigureAwait(false);
            Check(result.Status, result.ProtocolError);

            device.ConnectionStatusChanged += OnConnectionStatusChanged;
            OnConnectionStatusChanged(device, null);
        }

        public override async Task WriteAsync(BleCharacteristic characteristic, byte[] data, bool isConfirmed)
        {
            GattCharacteristic output = (GattCharacteristic)characteristic.Source!;
            GattWriteOption option = isConfirmed ? GattWriteOption.WriteWithResponse : GattWriteOption.WriteWithoutResponse;
            GattWriteResult result = await CallAsync(() => output.WriteValueWithResultAsync(data.AsBuffer(), option)).ConfigureAwait(false);
            Check(result.Status, result.ProtocolError);
        }

        public override void Dispose()
        {
            device.ConnectionStatusChanged -= OnConnectionStatusChanged;
            if (_input != null)
                _input.ValueChanged -= OnValueChanged;

            foreach (GattDeviceService service in _services)
                service.Dispose();

            session.Dispose();
            device.Dispose();
        }

        private void OnValueChanged(GattCharacteristic sender, GattValueChangedEventArgs e) => _onReceived?.Invoke(e.CharacteristicValue.ToArray());

        private void OnConnectionStatusChanged(BluetoothLEDevice sender, object? e)
        {
            if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
                _onLost?.Invoke();
        }

        private static BleFeatures ToFeatures(GattCharacteristicProperties properties)
            => (properties.HasFlag(GattCharacteristicProperties.Write) ? BleFeatures.Write : BleFeatures.None)
               | (properties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse) ? BleFeatures.WriteWithoutResponse : BleFeatures.None)
               | (properties.HasFlag(GattCharacteristicProperties.Notify) ? BleFeatures.Notify : BleFeatures.None)
               | (properties.HasFlag(GattCharacteristicProperties.Indicate) ? BleFeatures.Indicate : BleFeatures.None);

        #endregion
    }

    #endregion
}