using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// The stream of a <see cref="SimulatedAdapter"/>. A read that is already waiting ignores its cancellation token, as serial ports on Windows do.
/// </summary>
internal sealed class SimulatedStream(SimulatedAdapter adapter) : Stream
{
    #region Properties & Fields

    // Also protects the fields that are used for reading.
    private readonly Queue<byte[]> _incoming = [];
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ReadOnlyMemory<byte> _unread;

    private Exception? _error;
    private volatile bool _isDisconnected;
    private volatile bool _isDisposed;

    public override bool CanRead => !_isDisposed;
    public override bool CanWrite => !_isDisposed;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    #endregion

    #region Methods

    /// <summary>
    /// Makes data available for reading.
    /// </summary>
    public void Deliver(byte[] data)
    {
        lock (_incoming)
        {
            _incoming.Enqueue(data);
            Monitor.PulseAll(_incoming);
        }
    }

    /// <summary>
    /// Ends the connection from the side of the adapter. Data that was already delivered can still be read.
    /// </summary>
    public void Disconnect(Exception? error)
    {
        lock (_incoming)
        {
            _error = error;
            _isDisconnected = true;
            Monitor.PulseAll(_incoming);
        }
    }

    // Blocks without using the thread pool.
    public override int Read(Span<byte> buffer)
    {
        lock (_incoming)
        {
            while (_unread.IsEmpty)
            {
                ObjectDisposedException.ThrowIf(_isDisposed, this);

                if (_incoming.TryDequeue(out byte[]? data))
                    _unread = data;
                else if (!_isDisconnected)
                    Monitor.Wait(_incoming);
                else if (_error != null)
                    throw _error;
                else
                    return 0;
            }

            int count = Math.Min(Math.Min(buffer.Length, _unread.Length), adapter.MaximumReadLength);
            _unread.Span[..count].CopyTo(buffer);
            _unread = _unread[count..];
            return count;
        }
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<int>(Task.Run(() => Read(buffer.Span), CancellationToken.None));
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (adapter.IsWriteBlocked)
            _closed.Task.Wait();

        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (adapter.WriteError != null)
            throw adapter.WriteError;

        if (_isDisconnected)
            throw new IOException("The connection is lost.");

        adapter.Receive(buffer);
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (adapter.IsWriteBlocked)
            await _closed.Task.ConfigureAwait(false);

        await Task.Delay(adapter.WriteDelay, cancellationToken).ConfigureAwait(false);
        Write(buffer.Span);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Flush() { }

    public override Task FlushAsync(CancellationToken cancellationToken) => Task.Delay(adapter.FlushDelay, cancellationToken);

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_isDisposed)
        {
            lock (_incoming)
            {
                _isDisposed = true;
                Monitor.PulseAll(_incoming);
            }

            _closed.TrySetResult();
            Thread.Sleep(adapter.DisposeDelay);
            adapter.Release(this);

            if (adapter.DisposeError != null)
                throw adapter.DisposeError;
        }

        base.Dispose(disposing);
    }

    #endregion
}