using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Bluetooth;
using OBD.NET.Simulation;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// A device with Bluetooth Low Energy. It can stand in front of a <see cref="SimulatedAdapter"/>.
/// </summary>
/// <param name="adapter">The stream of the adapter, or <see langword="null"/> if the test sends the data itself.</param>
internal sealed class SimulatedBleDevice(Stream? adapter = null) : BleDevice
{
    #region Constants

    private const int NotificationLength = 20;

    #endregion

    #region Properties & Fields

    private readonly List<byte[]> _written = [];
    private Action<byte[]>? _onReceived;
    private Action? _onLost;

    public Dictionary<Guid, BleCharacteristic[]> Services { get; } = [];
    public int WriteLength { get; set; } = 20;
    public BleCharacteristic? Input { get; private set; }

    /// <summary>
    /// Gets or sets what the calls wait for.
    /// </summary>
    public Task Subscribing { get; set; } = Task.CompletedTask;
    public Task Writing { get; set; } = Task.CompletedTask;
    public Action Disposing { get; set; } = () => { };

    public SemaphoreSlim WriteStarted { get; } = new(0);
    public TaskCompletionSource Disposed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int DisposeCount { get; private set; }
    public bool? IsConfirmed { get; private set; }
    public BleCharacteristic? Output { get; private set; }

    public IReadOnlyList<byte[]> Written
    {
        get
        {
            lock (_written)
                return [.. _written];
        }
    }

    public override int MaxWriteLength => WriteLength;

    #endregion

    #region Methods

    public SimulatedBleDevice Offer(BleSerialProfile profile, BleFeatures notify = BleFeatures.Notify, BleFeatures write = BleFeatures.Write)
    {
        Services[profile.Service] = profile.Notify == profile.Write
                                        ? [new BleCharacteristic(profile.Notify, notify | write)]
                                        : [new BleCharacteristic(profile.Notify, notify), new BleCharacteristic(profile.Write, write)];
        return this;
    }

    public void Send(params byte[] data) => _onReceived!(data);

    public void Lose() => _onLost!();

    public override Task<IReadOnlyList<Guid>> GetServicesAsync() => Task.FromResult<IReadOnlyList<Guid>>([.. Services.Keys]);

    public override Task<IReadOnlyList<BleCharacteristic>> GetCharacteristicsAsync(Guid service) => Task.FromResult<IReadOnlyList<BleCharacteristic>>(Services[service]);

    public override async Task SubscribeAsync(BleCharacteristic characteristic, Action<byte[]> onReceived, Action onLost)
    {
        Input = characteristic;
        _onReceived = onReceived;
        _onLost = onLost;
        await Subscribing.ConfigureAwait(false);

        if (adapter != null)
            new Thread(PassOn) { IsBackground = true }.Start();
    }

    public override async Task WriteAsync(BleCharacteristic characteristic, byte[] data, bool isConfirmed)
    {
        lock (_written)
            _written.Add(data);

        Output = characteristic;
        IsConfirmed = isConfirmed;
        WriteStarted.Release();
        await Writing.ConfigureAwait(false);

        if (adapter != null)
            await adapter.WriteAsync(data).ConfigureAwait(false);
    }

    public override void Dispose()
    {
        DisposeCount++;
        Disposing();
        adapter?.Dispose();
        Disposed.TrySetResult();
    }

    private void PassOn()
    {
        byte[] buffer = new byte[NotificationLength];
        try
        {
            int count;
            while ((count = adapter!.Read(buffer)) > 0)
                Send(buffer[..count]);
        }
        catch
        {
            // The adapter was closed.
        }

        Lose();
    }

    #endregion
}