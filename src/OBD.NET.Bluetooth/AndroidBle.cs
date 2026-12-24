using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Android;
using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.Content;
using Android.Content.PM;
using Android.Locations;
using Java.Util;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Uses the Bluetooth Low Energy of Android. This is only part of the build for Android.
/// </summary>
internal static class AndroidBle
{
    #region Constants

    // Devices usually send something at least every second.
    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DisconnectTimeout = TimeSpan.FromSeconds(1);

    // Android sometimes fails for no reason, and it works right afterwards.
    private const int ConnectAttempts = 3;

    // Android 14 and newer ignore this and ask for the maximum.
    private const int PreferredMtu = 247;
    private const int DefaultMtu = 23;

    // The part of each message that is not data, and the most data a characteristic can hold.
    private const int WriteOverhead = 3;
    private const int MaximumWriteLength = 512;

    // The descriptor that turns on the data of a characteristic. It has the same id on all devices.
    private const string ConfigurationDescriptor = "00002902-0000-1000-8000-00805F9B34FB";

    // Android has no name for this one. It means that pairing has failed.
    private const GattStatus AuthenticationFailed = (GattStatus)137;

    #endregion

    #region Methods

    /// <summary>
    /// Searches for devices until the time is over.
    /// </summary>
    public static async Task ScanAsync(BleScan scan, TimeSpan duration, CancellationToken cancellationToken)
    {
        try
        {
            await WatchAsync(GetAdapter(), x =>
            {
                IEnumerable<Guid> services = x.ScanRecord?.ServiceUuids?.Select(y => ToGuid(y.Uuid!)) ?? [];
                scan.Add(x.Device!.Address!, x.ScanRecord?.DeviceName, services, x.Rssi);
                return false;
            }, duration, cancellationToken).ConfigureAwait(false);
        }
        catch (Java.Lang.SecurityException exception)
        {
            throw CreateAccessDenied(exception);
        }
    }

    public static async Task<BleDevice> ConnectAsync(string id, CancellationToken cancellationToken)
    {
        try
        {
            BluetoothDevice device = await FindAsync(GetAdapter(), id, cancellationToken).ConfigureAwait(false)
                                     ?? throw new SocketException((int)SocketError.HostDown, "The Bluetooth device was not found. It may be out of range or connected to another device.");

            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            stop.CancelAfter(ConnectTimeout);
            try
            {
                return await ConnectAsync(device, stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new SocketException((int)SocketError.HostDown, "The Bluetooth device doesn't answer. It may be out of range or connected to another device.");
            }
        }
        catch (Java.Lang.SecurityException exception)
        {
            throw CreateAccessDenied(exception);
        }
    }

    private static async Task<BleDevice> ConnectAsync(BluetoothDevice device, CancellationToken cancellationToken)
    {
        GattStatus? status = null;
        for (int i = 0; i < ConnectAttempts; i++)
        {
            Callback callback = new();
            BluetoothGatt gatt = Connect(device, callback) ?? throw new SocketException((int)SocketError.SocketError, "Android can't connect to the Bluetooth device.");
            Device result = new(gatt, callback);
            try
            {
                status = await callback.Connected.WaitAsync(cancellationToken).ConfigureAwait(false);
                if (status == GattStatus.Success)
                {
                    // Longer messages are faster, but everything also works without them. So it doesn't matter if this fails.
                    await callback.CallAsync(Call.RequestMtu, () => gatt.RequestMtu(PreferredMtu)).WaitAsync(cancellationToken).ConfigureAwait(false);
                    return result;
                }
            }
            catch
            {
                result.Dispose();
                throw;
            }

            result.Dispose();
        }

        throw new SocketException((int)SocketError.HostDown, $"The Bluetooth device can't be reached ({status}).");
    }

    // Without the transport, Android could use the classic Bluetooth if the device has both. Android 5 can't select it.
    private static BluetoothGatt? Connect(BluetoothDevice device, Callback callback)
        => OperatingSystem.IsAndroidVersionAtLeast(23)
               ? device.ConnectGatt(Android.App.Application.Context, false, callback, BluetoothTransports.Le)
               : device.ConnectGatt(Android.App.Application.Context, false, callback);

    private static async Task<BluetoothDevice?> FindAsync(BluetoothAdapter adapter, string id, CancellationToken cancellationToken)
    {
        // Android remembers paired devices and the ones it has seen since Bluetooth was turned on. It can connect to them right away.
        BluetoothDevice device = adapter.GetRemoteDevice(id)!;
        if (device.Type is BluetoothDeviceType.Le or BluetoothDeviceType.Dual)
            return device;

        // For all others it doesn't know the type of the address, which only the device itself tells.
        BluetoothDevice? found = null;
        await WatchAsync(adapter, x =>
        {
            if (!string.Equals(x.Device!.Address, id, StringComparison.OrdinalIgnoreCase))
                return false;

            found = x.Device;
            return true;
        }, SearchTimeout, cancellationToken).ConfigureAwait(false);

        return found;
    }

    /// <summary>
    /// Passes on everything the devices nearby send, until the time is over or the function returns <see langword="true"/>.
    /// </summary>
    private static async Task WatchAsync(BluetoothAdapter adapter, Func<ScanResult, bool> onReceived, TimeSpan duration, CancellationToken cancellationToken)
    {
        BluetoothLeScanner scanner = adapter.BluetoothLeScanner ?? throw CreateTurnedOff();
        ScanSettings settings = new ScanSettings.Builder().SetScanMode(Android.Bluetooth.LE.ScanMode.LowLatency)!.Build()!;

        Watcher watcher = new(onReceived);
        scanner.StartScan(null, settings, watcher);
        try
        {
            await watcher.Finished.WaitAsync(duration, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Android doesn't report this as an error. It just finds nothing.
            if (!watcher.HasReceived)
                CheckLocation();
        }
        finally
        {
            try
            {
                scanner.StopScan(watcher);
            }
            catch (Java.Lang.IllegalStateException)
            {
                // Bluetooth was turned off in the meantime.
            }
        }
    }

    // From Android 6 to 11, searching for devices counts as using the location.
    private static void CheckLocation()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(23) || OperatingSystem.IsAndroidVersionAtLeast(31))
            return;

        Context context = Android.App.Application.Context;
        bool isAllowed = (context.CheckSelfPermission(Manifest.Permission.AccessFineLocation) == Permission.Granted)
                         || (!OperatingSystem.IsAndroidVersionAtLeast(29) && (context.CheckSelfPermission(Manifest.Permission.AccessCoarseLocation) == Permission.Granted));
        if (!isAllowed)
            throw new SocketException((int)SocketError.AccessDenied, "The app is not allowed to search for Bluetooth devices. On Android 11 and older, it needs the permission ACCESS_FINE_LOCATION.");

        if (OperatingSystem.IsAndroidVersionAtLeast(28) && (context.GetSystemService(Context.LocationService) is LocationManager { IsLocationEnabled: false }))
            throw new SocketException((int)SocketError.AccessDenied, "Android 11 and older only find Bluetooth devices while the location is turned on in the settings.");
    }

    private static BluetoothAdapter GetAdapter()
    {
        BluetoothAdapter? adapter = AndroidBluetooth.GetAdapter();
        if ((adapter == null) || (Android.App.Application.Context.PackageManager?.HasSystemFeature(PackageManager.FeatureBluetoothLe) != true))
            throw new SocketException((int)SocketError.AddressFamilyNotSupported, "This device has no Bluetooth Low Energy.");

        return adapter.IsEnabled ? adapter : throw CreateTurnedOff();
    }

    private static SocketException CreateTurnedOff() => new((int)SocketError.NetworkDown, "Bluetooth is turned off.");

    private static SocketException CreateAccessDenied(Java.Lang.SecurityException exception)
        => new((int)SocketError.AccessDenied, $"The app is not allowed to use Bluetooth. It needs the permissions BLUETOOTH_SCAN and BLUETOOTH_CONNECT, or BLUETOOTH, BLUETOOTH_ADMIN and ACCESS_FINE_LOCATION on Android 11 and older ({exception.Message}).");

    // Tells what went wrong while talking to a device.
    private static void Check(GattStatus? status)
    {
        switch (status)
        {
            case GattStatus.Success:
                return;

            case null:
                throw new SocketException((int)SocketError.HostDown, "The connection to the Bluetooth device is lost.");

            case GattStatus.InsufficientAuthentication:
            case GattStatus.InsufficientEncryption:
            case AuthenticationFailed:
                throw new SocketException((int)SocketError.AccessDenied, "The Bluetooth device has to be paired first.");

            default:
                throw new SocketException((int)SocketError.SocketError, $"The Bluetooth device can't be used ({status}).");
        }
    }

    private static Guid ToGuid(UUID id) => Guid.Parse(id.ToString());

    #endregion

    #region Data

    private enum Call
    {
        RequestMtu,
        DiscoverServices,
        WriteDescriptor,
        WriteCharacteristic
    }

    private sealed class Watcher(Func<ScanResult, bool> onReceived) : ScanCallback
    {
        #region Properties & Fields

        private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _hasReceived;

        public Task Finished => _finished.Task;
        public bool HasReceived => _hasReceived;

        #endregion

        #region Methods

        public override void OnScanResult(ScanCallbackType callbackType, ScanResult? result)
        {
            if (result?.Device == null)
                return;

            _hasReceived = true;
            if (onReceived(result))
                _finished.TrySetResult();
        }

        public override void OnScanFailed(ScanFailure errorCode)
            => _finished.TrySetException(errorCode == ScanFailure.ScanningTooFrequently
                                             ? new SocketException((int)SocketError.TryAgain, "The app has searched for Bluetooth devices too often. Try it again in half a minute.")
                                             : new SocketException((int)SocketError.SocketError, $"Android can't search for Bluetooth devices ({errorCode})."));

        #endregion
    }

    /// <summary>
    /// Receives everything Android reports about a device. Android uses its own threads for this, but only one at a time.
    /// </summary>
    private sealed class Callback : BluetoothGattCallback
    {
        #region Properties & Fields

        private readonly TaskCompletionSource<GattStatus?> _connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _disconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Protects the fields below.
        private readonly Lock _lock = new();
        private Call _call;
        private TaskCompletionSource<GattStatus?>? _result;
        private Action<byte[]>? _onReceived;
        private Action? _onLost;
        private bool _isLost;

        private volatile int _mtu = DefaultMtu;

        /// <summary>
        /// Gets how connecting has ended.
        /// </summary>
        public Task<GattStatus?> Connected => _connected.Task;
        public Task Disconnected => _disconnected.Task;
        public int Mtu => _mtu;

        #endregion

        #region Methods

        /// <summary>
        /// Starts a call and waits for its result. Android only allows one at a time.
        /// </summary>
        /// <returns>The result, or <see langword="null"/> if the connection is lost.</returns>
        public async Task<GattStatus?> CallAsync(Call call, Func<bool> start)
        {
            TaskCompletionSource<GattStatus?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_lock)
            {
                if (_isLost)
                    return null;

                // This has to happen first, because the result can arrive before the call returns.
                _call = call;
                _result = result;
            }

            try
            {
                if (!start())
                    return GattStatus.Failure;
            }
            catch (Java.Lang.SecurityException exception)
            {
                throw CreateAccessDenied(exception);
            }

            return await result.Task.ConfigureAwait(false);
        }

        public void Listen(Action<byte[]> onReceived, Action onLost)
        {
            bool isLost;
            lock (_lock)
            {
                _onReceived = onReceived;
                _onLost = onLost;
                isLost = _isLost;
            }

            if (isLost)
                onLost();
        }

        public override void OnConnectionStateChange(BluetoothGatt? gatt, GattStatus status, ProfileState newState)
        {
            if ((newState == ProfileState.Connected) && (status == GattStatus.Success))
            {
                _connected.TrySetResult(status);
                return;
            }

            TaskCompletionSource<GattStatus?>? result;
            Action? onLost;
            lock (_lock)
            {
                _isLost = true;
                result = _result;
                onLost = _onLost;
            }

            _connected.TrySetResult(status == GattStatus.Success ? null : status);
            _disconnected.TrySetResult();
            result?.TrySetResult(null);
            onLost?.Invoke();
        }

        public override void OnMtuChanged(BluetoothGatt? gatt, int mtu, GattStatus status)
        {
            if (status == GattStatus.Success)
                _mtu = mtu;

            Finish(Call.RequestMtu, status);
        }

        public override void OnServicesDiscovered(BluetoothGatt? gatt, GattStatus status) => Finish(Call.DiscoverServices, status);

        public override void OnDescriptorWrite(BluetoothGatt? gatt, BluetoothGattDescriptor? descriptor, GattStatus status) => Finish(Call.WriteDescriptor, status);

        public override void OnCharacteristicWrite(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic, GattStatus status) => Finish(Call.WriteCharacteristic, status);

        // Used by Android 13 and newer.
        public override void OnCharacteristicChanged(BluetoothGatt gatt, BluetoothGattCharacteristic characteristic, byte[] value) => Receive(value);

        // Used by Android 12 and older.
        public override void OnCharacteristicChanged(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(33) && (characteristic?.GetValue() is { } value))
                Receive(value);
        }

        // Android can also report things nobody has asked for, such as a new length of the messages.
        private void Finish(Call call, GattStatus status)
        {
            TaskCompletionSource<GattStatus?>? result;
            lock (_lock)
                result = _call == call ? _result : null;

            result?.TrySetResult(status);
        }

        private void Receive(byte[] data)
        {
            Action<byte[]>? onReceived;
            lock (_lock)
                onReceived = _onReceived;

            onReceived?.Invoke(data);
        }

        #endregion
    }

    private sealed class Device(BluetoothGatt gatt, Callback callback) : BleDevice
    {
        #region Properties & Fields

        public override int MaxWriteLength => Math.Min(callback.Mtu - WriteOverhead, MaximumWriteLength);

        #endregion

        #region Methods

        public override async Task<IReadOnlyList<Guid>> GetServicesAsync()
        {
            Check(await callback.CallAsync(Call.DiscoverServices, gatt.DiscoverServices).ConfigureAwait(false));
            return [.. gatt.Services!.Select(x => ToGuid(x.Uuid!))];
        }

        // Android has already asked for them together with the services.
        public override Task<IReadOnlyList<BleCharacteristic>> GetCharacteristicsAsync(Guid service)
        {
            BluetoothGattService source = gatt.Services!.First(x => ToGuid(x.Uuid!) == service);
            return Task.FromResult<IReadOnlyList<BleCharacteristic>>([.. source.Characteristics!.Select(x => new BleCharacteristic(ToGuid(x.Uuid!), ToFeatures(x.Properties), x))]);
        }

        public override async Task SubscribeAsync(BleCharacteristic characteristic, Action<byte[]> onReceived, Action onLost)
        {
            callback.Listen(onReceived, onLost);

            // The first call is only for Android itself, the second one is for the device.
            BluetoothGattCharacteristic input = (BluetoothGattCharacteristic)characteristic.Source!;
            if (!gatt.SetCharacteristicNotification(input, true))
                Check(GattStatus.Failure);

            BluetoothGattDescriptor descriptor = input.GetDescriptor(UUID.FromString(ConfigurationDescriptor))
                                                 ?? throw new SocketException((int)SocketError.ConnectionRefused, "The Bluetooth device doesn't allow to turn on its serial port.");
            byte[] value = [.. (characteristic.Features.HasFlag(BleFeatures.Notify) ? BluetoothGattDescriptor.EnableNotificationValue : BluetoothGattDescriptor.EnableIndicationValue)!];
            Check(await callback.CallAsync(Call.WriteDescriptor, () => Write(descriptor, value)).ConfigureAwait(false));
        }

        public override async Task WriteAsync(BleCharacteristic characteristic, byte[] data, bool isConfirmed)
        {
            BluetoothGattCharacteristic output = (BluetoothGattCharacteristic)characteristic.Source!;
            GattWriteType type = isConfirmed ? GattWriteType.Default : GattWriteType.NoResponse;
            Check(await callback.CallAsync(Call.WriteCharacteristic, () => Write(output, data, type)).ConfigureAwait(false));
        }

        public override void Dispose()
        {
            try
            {
                gatt.Disconnect();

                // Without this, the device could still be busy when the app connects to it again. If it was never connected, nothing is reported.
                if (callback.Connected.IsCompleted)
                    callback.Disconnected.Wait(DisconnectTimeout);
            }
            finally
            {
                gatt.Close();
            }
        }

        private bool Write(BluetoothGattDescriptor descriptor, byte[] value)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
                return gatt.WriteDescriptor(descriptor, value) == (int)CurrentBluetoothStatusCodes.Success;

            descriptor.SetValue(value);
            return gatt.WriteDescriptor(descriptor);
        }

        private bool Write(BluetoothGattCharacteristic characteristic, byte[] data, GattWriteType type)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(33))
                return gatt.WriteCharacteristic(characteristic, data, (int)type) == (int)CurrentBluetoothStatusCodes.Success;

            characteristic.WriteType = type;
            characteristic.SetValue(data);
            return gatt.WriteCharacteristic(characteristic);
        }

        private static BleFeatures ToFeatures(GattProperty properties)
            => (properties.HasFlag(GattProperty.Write) ? BleFeatures.Write : BleFeatures.None)
               | (properties.HasFlag(GattProperty.WriteNoResponse) ? BleFeatures.WriteWithoutResponse : BleFeatures.None)
               | (properties.HasFlag(GattProperty.Notify) ? BleFeatures.Notify : BleFeatures.None)
               | (properties.HasFlag(GattProperty.Indicate) ? BleFeatures.Indicate : BleFeatures.None);

        #endregion
    }

    #endregion
}