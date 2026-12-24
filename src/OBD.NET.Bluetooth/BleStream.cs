using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Turns the serial port of a <see cref="BleDevice"/> into a stream. This part is the same on all systems.
/// </summary>
internal sealed class BleStream : Stream
{
    #region Constants

    // What every device has to accept at once.
    private const int MinimumWriteLength = 20;

    #endregion

    #region Properties & Fields

    private readonly BleDevice _device;
    private readonly BleCharacteristic _output;

    // Also protects the fields that are used for reading.
    private readonly Queue<byte[]> _incoming = [];
    private ReadOnlyMemory<byte> _unread;
    private bool _isLost;

    // Cancelled when the stream is closed or the connection is lost. It has no timer, so it doesn't have to be disposed.
    private readonly CancellationTokenSource _ended = new();

    private readonly Lock _closeLock = new();
    private bool _isClosed;
    private volatile bool _isDisposed;

    public override bool CanRead => !_isDisposed;
    public override bool CanWrite => !_isDisposed;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    #endregion

    #region Constructors

    private BleStream(BleDevice device, BleCharacteristic output)
    {
        this._device = device;
        this._output = output;
    }

    #endregion

    #region Methods - Opening

    /// <summary>
    /// Connects to a device and opens its serial port. The returned stream owns the device, and it is disconnected if this fails.
    /// </summary>
    /// <param name="connect">Connects to the device. It should stop when the token is cancelled, but it doesn't have to.</param>
    /// <param name="profile">The profile of the device, or <see langword="null"/> to try the known ones.</param>
    /// <param name="timeout">How long all of this may take.</param>
    /// <param name="cancellationToken">Stops waiting for the connection.</param>
    public static async Task<BleStream> OpenAsync(Func<CancellationToken, Task<BleDevice>> connect, BleSerialProfile? profile, TimeSpan timeout, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stop.CancelAfter(timeout);
        try
        {
            BleDevice device = await ConnectAsync(connect, stop.Token).ConfigureAwait(false);
            try
            {
                return await OpenSerialPortAsync(device, profile, stop.Token).ConfigureAwait(false);
            }
            catch
            {
                await Task.Run(() => Close(device), CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new SocketException((int)SocketError.TimedOut);
        }
    }

    private static async Task<BleDevice> ConnectAsync(Func<CancellationToken, Task<BleDevice>> connect, CancellationToken cancellationToken)
    {
        Task<BleDevice> connecting = connect(cancellationToken);
        try
        {
            return await connecting.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Without this, a device that connects later would stay connected, and nobody else could use it.
            _ = CloseOnceConnectedAsync(connecting);
            throw;
        }
    }

    private static async Task CloseOnceConnectedAsync(Task<BleDevice> connecting)
    {
        try
        {
            Close(await connecting.ConfigureAwait(false));
        }
        catch
        {
            // The caller already knows that connecting has failed.
        }
    }

    private static async Task<BleStream> OpenSerialPortAsync(BleDevice device, BleSerialProfile? profile, CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> services = await device.GetServicesAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        foreach (BleSerialProfile candidate in (profile == null) ? BleSerialProfile.Known : [profile])
        {
            if (!services.Contains(candidate.Service))
                continue;

            IReadOnlyList<BleCharacteristic> characteristics = await device.GetCharacteristicsAsync(candidate.Service).WaitAsync(cancellationToken).ConfigureAwait(false);
            BleCharacteristic? input = Find(characteristics, candidate.Notify, BleFeatures.Notify | BleFeatures.Indicate);
            BleCharacteristic? output = Find(characteristics, candidate.Write, BleFeatures.Write | BleFeatures.WriteWithoutResponse);
            if ((input == null) || (output == null))
                continue;

            BleStream stream = new(device, output);
            await device.SubscribeAsync(input, stream.Receive, stream.Lose).WaitAsync(cancellationToken).ConfigureAwait(false);
            return stream;
        }

        // The list helps to find the right profile for an adapter that isn't known yet.
        throw new SocketException((int)SocketError.ConnectionRefused, $"The device has no serial port that is known. It may not be an adapter, or it needs a {nameof(BleSerialProfile)}. Its services are: {string.Join(", ", services)}");
    }

    private static BleCharacteristic? Find(IReadOnlyList<BleCharacteristic> characteristics, Guid id, BleFeatures features)
        => characteristics.FirstOrDefault(x => (x.Id == id) && ((x.Features & features) != 0));

    #endregion

    #region Methods - Reading

    private void Receive(byte[] data)
    {
        lock (_incoming)
        {
            _incoming.Enqueue(data);
            Monitor.PulseAll(_incoming);
        }
    }

    private void Lose()
    {
        lock (_incoming)
        {
            _isLost = true;
            Monitor.PulseAll(_incoming);
        }

        _ended.Cancel();
    }

    // Blocks without using the thread pool. Data that arrived before the connection was lost can still be read.
    public override int Read(Span<byte> buffer)
    {
        lock (_incoming)
        {
            while (_unread.IsEmpty)
            {
                ObjectDisposedException.ThrowIf(_isDisposed, this);

                if (_incoming.TryDequeue(out byte[]? data))
                    _unread = data;
                else if (_isLost)
                    return 0;
                else
                    Monitor.Wait(_incoming);
            }

            int count = Math.Min(buffer.Length, _unread.Length);
            _unread.Span[..count].CopyTo(buffer);
            _unread = _unread[count..];
            return count;
        }
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    // The session reads on a thread of its own, so this doesn't have to be efficient. A read that has started can only be ended by closing the stream.
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => new(Task.Run(() => Read(buffer.Span), cancellationToken));

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    #endregion

    #region Methods - Writing

    // On another thread, so that waiting for it can't block something the system needs to finish the call.
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        byte[] data = buffer.ToArray();
        Task.Run(() => WritePartsAsync(data)).GetAwaiter().GetResult();
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    // Can't be cancelled once it has started, because nobody would know how much of the data has reached the device.
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        => cancellationToken.IsCancellationRequested ? ValueTask.FromCanceled(cancellationToken) : new ValueTask(WritePartsAsync(buffer));

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    // The systems could split the data themselves, but some adapters, such as the OBDLink CX, don't support how they do it. They also need the pause between the parts.
    private async Task WritePartsAsync(ReadOnlyMemory<byte> data)
    {
        // Without a confirmation, data can get lost if the adapter is busy.
        bool isConfirmed = _output.Features.HasFlag(BleFeatures.Write);

        while (!data.IsEmpty)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (_ended.IsCancellationRequested)
                throw new IOException("The connection is lost.");

            int count = Math.Min(data.Length, Math.Max(_device.MaxWriteLength, MinimumWriteLength));
            try
            {
                await _device.WriteAsync(_output, data[..count].ToArray(), isConfirmed).WaitAsync(_ended.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException exception)
            {
                throw new IOException("The connection was closed.", exception);
            }

            data = data[count..];
        }
    }

    // Everything is sent right away, so there is nothing to wait for.
    public override void Flush() { }

    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    #endregion

    #region Methods - Closing

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (_incoming)
            {
                _isDisposed = true;
                Monitor.PulseAll(_incoming);
            }

            _ended.Cancel();

            // If the device is already being disconnected, this waits for it, so that the caller can connect again afterwards.
            lock (_closeLock)
            {
                if (!_isClosed)
                {
                    _isClosed = true;
                    Close(_device);
                }
            }
        }

        base.Dispose(disposing);
    }

    // Disconnecting can take a moment, so this doesn't happen on the thread of the caller.
    public override async ValueTask DisposeAsync()
    {
        await Task.Run(Dispose).ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    private static void Close(BleDevice device)
    {
        try
        {
            device.Dispose();
        }
        catch
        {
            // The connection is gone anyway.
        }
    }

    #endregion
}