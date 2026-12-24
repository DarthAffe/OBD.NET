using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace OBD.NET.Bluetooth;

/// <summary>
/// A device that is connected through Bluetooth Low Energy. Each system has its own implementation.
/// </summary>
/// <remarks>
/// Disposing disconnects the device. It can happen while other calls are still waiting. They don't have to end then, because nobody waits for them anymore.
/// </remarks>
internal abstract class BleDevice : IDisposable
{
    #region Properties & Fields

    /// <summary>
    /// Gets how many bytes can be written at once. This can change while the device is connected.
    /// </summary>
    public abstract int MaxWriteLength { get; }

    #endregion

    #region Methods

    /// <summary>
    /// Asks the device which services it has.
    /// </summary>
    public abstract Task<IReadOnlyList<Guid>> GetServicesAsync();

    /// <summary>
    /// Asks the device which characteristics one of its services has.
    /// </summary>
    public abstract Task<IReadOnlyList<BleCharacteristic>> GetCharacteristicsAsync(Guid service);

    /// <summary>
    /// Starts to receive data. This is only called once.
    /// </summary>
    /// <param name="characteristic">Where the data comes from.</param>
    /// <param name="onReceived">Has to be called for all data, one after the other and in the right order.</param>
    /// <param name="onLost">Has to be called when the connection is lost, even if that happens during this call.</param>
    public abstract Task SubscribeAsync(BleCharacteristic characteristic, Action<byte[]> onReceived, Action onLost);

    /// <summary>
    /// Writes data and waits until the device or at least the system has accepted it.
    /// </summary>
    /// <param name="characteristic">Where the data goes to.</param>
    /// <param name="data">Not more than <see cref="MaxWriteLength"/> bytes.</param>
    /// <param name="isConfirmed">Specifies if the device has to confirm the data.</param>
    public abstract Task WriteAsync(BleCharacteristic characteristic, byte[] data, bool isConfirmed);

    public abstract void Dispose();

    #endregion
}

/// <summary>
/// A characteristic of a <see cref="BleDevice"/>.
/// </summary>
/// <param name="Id">The id of the characteristic.</param>
/// <param name="Features">What it can be used for.</param>
/// <param name="Source">The object of the system.</param>
internal sealed record BleCharacteristic(Guid Id, BleFeatures Features, object? Source = null);

/// <summary>
/// What a characteristic can be used for.
/// </summary>
[Flags]
internal enum BleFeatures
{
    None = 0,

    /// <summary>
    /// Writing that the device confirms.
    /// </summary>
    Write = 1,

    /// <summary>
    /// Writing that the device doesn't confirm.
    /// </summary>
    WriteWithoutResponse = 2,

    /// <summary>
    /// The device can send data that is not confirmed.
    /// </summary>
    Notify = 4,

    /// <summary>
    /// The device can send data that the system confirms.
    /// </summary>
    Indicate = 8
}