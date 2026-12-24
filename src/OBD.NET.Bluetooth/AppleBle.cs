using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using CoreBluetooth;
using CoreFoundation;
using Foundation;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Uses the Bluetooth Low Energy of iOS and macOS. This is only part of the builds for them.
/// </summary>
internal static class AppleBle
{
    #region Constants

    // The system asks the user for the permission at first, so this includes the time to answer.
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DisconnectTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(0.5);

    // The most data a characteristic can hold.
    private const int MaximumWriteLength = 512;

    // Tells that the strength of the signal is not known.
    private const int UnknownSignalStrength = 127;

    private const string UsageDescription = "NSBluetoothAlwaysUsageDescription";

    #endregion

    #region Methods

    /// <summary>
    /// Searches for devices until the time is over.
    /// </summary>
    public static async Task ScanAsync(BleScan scan, TimeSpan duration, CancellationToken cancellationToken)
    {
        Central central = Central.Create();
        try
        {
            await central.StartAsync(cancellationToken).ConfigureAwait(false);
            central.StartScan(scan);
            await central.Lost.WaitAsync(duration, cancellationToken).ConfigureAwait(false);

            throw CreateException(CBManagerState.PoweredOff);
        }
        catch (TimeoutException)
        {
            // This is how a search usually ends.
        }
        finally
        {
            central.Close();
        }
    }

    public static async Task<BleDevice> ConnectAsync(string id, CancellationToken cancellationToken)
    {
        Central central = Central.Create();
        try
        {
            await central.StartAsync(cancellationToken).ConfigureAwait(false);

            // The system chooses the ids itself, so it's no use to search for one it doesn't know.
            CBPeripheral peripheral = central.Find(id)
                                      ?? throw new SocketException((int)SocketError.HostDown, "The Bluetooth device is not known here. Search for it again, because the id of a device is only valid where it was found.");

            NSError? error = await central.ConnectAsync(peripheral).WaitAsync(ConnectTimeout, cancellationToken).ConfigureAwait(false);
            if (error != null)
                throw new SocketException((int)SocketError.HostDown, $"The Bluetooth device can't be reached ({error.LocalizedDescription}).");

            return new Device(central, peripheral);
        }
        catch (TimeoutException)
        {
            // The system itself would try it forever.
            central.Close();
            throw new SocketException((int)SocketError.HostDown, "The Bluetooth device doesn't answer. It may be out of range or connected to another device.");
        }
        catch
        {
            central.Close();
            throw;
        }
    }

    private static SocketException CreateException(CBManagerState state)
        => state switch
        {
            CBManagerState.PoweredOff => new SocketException((int)SocketError.NetworkDown, "Bluetooth is turned off."),
            CBManagerState.Unsupported => new SocketException((int)SocketError.AddressFamilyNotSupported, "This device has no Bluetooth Low Energy."),
            CBManagerState.Unauthorized => new SocketException((int)SocketError.AccessDenied, "The app is not allowed to use Bluetooth. The user can change this in the settings. Mac apps with a sandbox also need the entitlement com.apple.security.device.bluetooth."),
            _ => new SocketException((int)SocketError.SocketError, $"Bluetooth can't be used ({state}).")
        };

    private static SocketException CreateLost() => new((int)SocketError.HostDown, "The connection to the Bluetooth device is lost.");

    // Tells what went wrong while talking to a device.
    private static void Check(NSError? error)
    {
        if (error == null)
            return;

        if ((error.Domain == CBATTError.Success.GetDomain()?.ToString())
            && ((CBATTError)(long)error.Code is CBATTError.InsufficientAuthentication or CBATTError.InsufficientEncryption or CBATTError.InsufficientEncryptionKeySize))
            throw new SocketException((int)SocketError.AccessDenied, "The Bluetooth device has to be paired first.");

        throw new SocketException((int)SocketError.SocketError, $"The Bluetooth device can't be used ({error.LocalizedDescription}).");
    }

    #endregion

    #region Data

    private enum Call
    {
        DiscoverServices,
        DiscoverCharacteristics,
        Subscribe,
        Write,
        WaitForSpace
    }

    /// <summary>
    /// Gives access to Bluetooth, and receives everything the system reports about it. The system does this on a queue, so only one thing happens at a time.
    /// </summary>
    /// <remarks>
    /// Exceptions in these methods would end the app. All tasks continue on other threads, so that nothing can block the queue.
    /// </remarks>
    private sealed class Central : CBCentralManagerDelegate
    {
        #region Properties & Fields

        private readonly DispatchQueue _queue = new("OBD.NET.Bluetooth");
        private readonly CBCentralManager _manager;

        private readonly TaskCompletionSource<CBManagerState> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<NSError?> _connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _lost = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private volatile BleScan? _scan;

        // The system cancels the connection when nobody holds this anymore.
        private CBPeripheral? _peripheral;

        /// <summary>
        /// Gets a task that ends when the device is disconnected or Bluetooth is turned off.
        /// </summary>
        public Task Lost => _lost.Task;

        #endregion

        #region Constructors

        private Central()
        {
            // The app gets an error if Bluetooth is turned off, so the system doesn't have to show a message, too.
            this._manager = new CBCentralManager(this, _queue, new CBCentralInitOptions { ShowPowerAlert = false });
        }

        #endregion

        #region Methods

        public static Central Create()
        {
            // The system would end the app without telling it why.
            if (NSBundle.MainBundle.ObjectForInfoDictionary(UsageDescription) == null)
                throw new SocketException((int)SocketError.AccessDenied, $"The app is not allowed to use Bluetooth. Its Info.plist needs the key {UsageDescription}.");

            return new Central();
        }

        /// <summary>
        /// Waits until Bluetooth can be used.
        /// </summary>
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            CBManagerState state;
            try
            {
                state = await _started.Task.WaitAsync(StartTimeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new SocketException((int)SocketError.TimedOut, "Bluetooth is not ready. Maybe the user was asked for the permission and hasn't answered yet.");
            }

            if (state != CBManagerState.PoweredOn)
                throw CreateException(state);
        }

        public void StartScan(BleScan scan)
        {
            _scan = scan;

            // Devices often don't send their name at first, and by default the system reports each of them only once.
            _manager.ScanForPeripherals((CBUUID[]?)null, new PeripheralScanningOptions { AllowDuplicatesKey = true });
        }

        public CBPeripheral? Find(string id)
        {
            using NSUuid uuid = new(id);
            return _manager.RetrievePeripheralsWithIdentifiers([uuid]).FirstOrDefault();
        }

        /// <returns>What went wrong, or <see langword="null"/> if the device is connected.</returns>
        public Task<NSError?> ConnectAsync(CBPeripheral peripheral)
        {
            _peripheral = peripheral;
            _manager.ConnectPeripheral(peripheral, (NSDictionary?)null);
            return _connected.Task;
        }

        /// <summary>
        /// Ends everything. This may only be called once.
        /// </summary>
        public void Close()
        {
            if (!_lost.Task.IsCompleted)
            {
                if (_scan != null)
                    _manager.StopScan();

                if (_peripheral != null)
                {
                    _manager.CancelPeripheralConnection(_peripheral);

                    // Without this, the device could still be busy when the app connects to it again. If it was never connected, nothing is reported.
                    if (_connected.Task.IsCompleted)
                        _lost.Task.Wait(DisconnectTimeout);
                }
            }

            // On the queue, because the system could be about to report something.
            _queue.DispatchAsync(() =>
            {
                if (_peripheral != null)
                    _peripheral.WeakDelegate = null;

                _manager.WeakDelegate = null;
                _manager.Dispose();
            });
        }

        public override void UpdatedState(CBCentralManager central)
        {
            CBManagerState state = central.State;

            // The first ones only tell that the real state will follow.
            if (!_started.Task.IsCompleted && (state is CBManagerState.Unknown or CBManagerState.Resetting))
                return;

            _started.TrySetResult(state);
            if (state != CBManagerState.PoweredOn)
                _lost.TrySetResult();
        }

        public override void DiscoveredPeripheral(CBCentralManager central, CBPeripheral peripheral, NSDictionary advertisementData, NSNumber RSSI)
        {
            AdvertisementData data = new(advertisementData);
            int signalStrength = RSSI.Int32Value;
            _scan?.Add(peripheral.Identifier.AsString(), data.LocalName ?? peripheral.Name, data.ServiceUuids?.Select(x => BleSerialProfile.ParseId(x.Uuid)) ?? [],
                       signalStrength == UnknownSignalStrength ? int.MinValue : signalStrength);
        }

        public override void ConnectedPeripheral(CBCentralManager central, CBPeripheral peripheral) => _connected.TrySetResult(null);

        public override void FailedToConnectPeripheral(CBCentralManager central, CBPeripheral peripheral, NSError? error)
        {
            _connected.TrySetResult(error ?? new NSError(CBError.ConnectionFailed.GetDomain()!, (int)CBError.ConnectionFailed));
            _lost.TrySetResult();
        }

        public override void DisconnectedPeripheral(CBCentralManager central, CBPeripheral peripheral, NSError? error) => _lost.TrySetResult();

        #endregion
    }

    /// <summary>
    /// Receives everything the system reports about a device, on the queue of its <see cref="Central"/>.
    /// </summary>
    private sealed class Listener : CBPeripheralDelegate
    {
        #region Properties & Fields

        // Protects the fields below.
        private readonly Lock _lock = new();
        private Call _call;
        private TaskCompletionSource<NSError?>? _result;

        private volatile Action<byte[]>? _onReceived;

        #endregion

        #region Methods

        /// <summary>
        /// Gets the result of the next call. This has to happen first, because the result can arrive before the call returns.
        /// </summary>
        public Task<NSError?> Expect(Call call)
        {
            TaskCompletionSource<NSError?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_lock)
            {
                _call = call;
                _result = result;
            }

            return result.Task;
        }

        public void Listen(Action<byte[]> onReceived) => _onReceived = onReceived;

        public override void DiscoveredService(CBPeripheral peripheral, NSError? error) => Finish(Call.DiscoverServices, error);

        public override void DiscoveredCharacteristics(CBPeripheral peripheral, CBService service, NSError? error) => Finish(Call.DiscoverCharacteristics, error);

        public override void UpdatedNotificationState(CBPeripheral peripheral, CBCharacteristic characteristic, NSError? error) => Finish(Call.Subscribe, error);

        public override void WroteCharacteristicValue(CBPeripheral peripheral, CBCharacteristic characteristic, NSError? error) => Finish(Call.Write, error);

        public override void IsReadyToSendWriteWithoutResponse(CBPeripheral peripheral) => Finish(Call.WaitForSpace, null);

        // The value has to be read right away, because the next one replaces it.
        public override void UpdatedCharacterteristicValue(CBPeripheral peripheral, CBCharacteristic characteristic, NSError? error)
        {
            if ((error == null) && (characteristic.Value is { } value))
                _onReceived?.Invoke(value.ToArray());
        }

        private void Finish(Call call, NSError? error)
        {
            TaskCompletionSource<NSError?>? result;
            lock (_lock)
                result = _call == call ? _result : null;

            result?.TrySetResult(error);
        }

        #endregion
    }

    private sealed class Device : BleDevice
    {
        #region Properties & Fields

        private readonly Central _central;
        private readonly CBPeripheral _peripheral;

        // The system doesn't hold this itself.
        private readonly Listener _listener = new();

        // For confirmed data, the system reports a length that it would split itself, which some adapters don't support.
        public override int MaxWriteLength => (int)Math.Min(_peripheral.GetMaximumWriteValueLength(CBCharacteristicWriteType.WithoutResponse), MaximumWriteLength);

        #endregion

        #region Constructors

        public Device(Central central, CBPeripheral peripheral)
        {
            this._central = central;
            this._peripheral = peripheral;

            peripheral.Delegate = _listener;
        }

        #endregion

        #region Methods

        public override async Task<IReadOnlyList<Guid>> GetServicesAsync()
        {
            await CallAsync(Call.DiscoverServices, _peripheral.DiscoverServices).ConfigureAwait(false);
            return [.. (_peripheral.Services ?? []).Select(x => BleSerialProfile.ParseId(x.UUID.Uuid))];
        }

        public override async Task<IReadOnlyList<BleCharacteristic>> GetCharacteristicsAsync(Guid service)
        {
            CBService source = _peripheral.Services!.First(x => BleSerialProfile.ParseId(x.UUID.Uuid) == service);
            await CallAsync(Call.DiscoverCharacteristics, () => _peripheral.DiscoverCharacteristics(source)).ConfigureAwait(false);
            return [.. (source.Characteristics ?? []).Select(x => new BleCharacteristic(BleSerialProfile.ParseId(x.UUID.Uuid), ToFeatures(x.Properties), x))];
        }

        // The system decides itself between notifications and indications.
        public override async Task SubscribeAsync(BleCharacteristic characteristic, Action<byte[]> onReceived, Action onLost)
        {
            _listener.Listen(onReceived);
            _ = _central.Lost.ContinueWith(_ => onLost(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

            await CallAsync(Call.Subscribe, () => _peripheral.SetNotifyValue(true, (CBCharacteristic)characteristic.Source!)).ConfigureAwait(false);
        }

        public override async Task WriteAsync(BleCharacteristic characteristic, byte[] data, bool isConfirmed)
        {
            CBCharacteristic output = (CBCharacteristic)characteristic.Source!;
            using NSData value = NSData.FromArray(data);

            if (isConfirmed)
            {
                await CallAsync(Call.Write, () => _peripheral.WriteValue(value, output, CBCharacteristicWriteType.WithResponse)).ConfigureAwait(false);
                return;
            }

            await WaitForSpaceAsync().ConfigureAwait(false);
            _peripheral.WriteValue(value, output, CBCharacteristicWriteType.WithoutResponse);
        }

        public override void Dispose() => _central.Close();

        // Without this, the system could throw the data away.
        private async Task WaitForSpaceAsync()
        {
            Task<NSError?> space = _listener.Expect(Call.WaitForSpace);
            if (!_peripheral.CanSendWriteWithoutResponse)
            {
                try
                {
                    await Task.WhenAny(space, _central.Lost).WaitAsync(SendTimeout).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    // Some versions of iOS are said to never report it, although writing works.
                }
            }

            if (_central.Lost.IsCompleted)
                throw CreateLost();
        }

        // Starts a call and waits for its result. Nothing is reported anymore once the connection is lost.
        private async Task CallAsync(Call call, Action start)
        {
            if (_central.Lost.IsCompleted)
                throw CreateLost();

            Task<NSError?> result = _listener.Expect(call);
            start();
            if (await Task.WhenAny(result, _central.Lost).ConfigureAwait(false) != result)
                throw CreateLost();

            Check(await result.ConfigureAwait(false));
        }

        private static BleFeatures ToFeatures(CBCharacteristicProperties properties)
            => (properties.HasFlag(CBCharacteristicProperties.Write) ? BleFeatures.Write : BleFeatures.None)
               | (properties.HasFlag(CBCharacteristicProperties.WriteWithoutResponse) ? BleFeatures.WriteWithoutResponse : BleFeatures.None)
               | (properties.HasFlag(CBCharacteristicProperties.Notify) || properties.HasFlag(CBCharacteristicProperties.NotifyEncryptionRequired) ? BleFeatures.Notify : BleFeatures.None)
               | (properties.HasFlag(CBCharacteristicProperties.Indicate) || properties.HasFlag(CBCharacteristicProperties.IndicateEncryptionRequired) ? BleFeatures.Indicate : BleFeatures.None);

        #endregion
    }

    #endregion
}