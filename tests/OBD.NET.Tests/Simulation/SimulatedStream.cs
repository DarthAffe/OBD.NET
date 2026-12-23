using System;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// The stream of a <see cref="SimulatedAdapter"/>. A read that is already waiting ignores its cancellation token, as serial ports on Windows do.
/// </summary>
internal sealed class SimulatedStream(SimulatedAdapter adapter) : Stream
{
    #region Properties & Fields

    private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
    private ReadOnlyMemory<byte> _unread;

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
    public void Deliver(byte[] data) => _incoming.Writer.TryWrite(data);

    /// <summary>
    /// Ends the connection from the side of the adapter. Data that was already delivered can still be read.
    /// </summary>
    public void Disconnect(Exception? error)
    {
        _isDisconnected = true;
        _incoming.Writer.TryComplete(error);
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        while (_unread.IsEmpty)
        {
            if (_incoming.Reader.TryRead(out byte[]? data))
                _unread = data;
            else if (!await _incoming.Reader.WaitToReadAsync(CancellationToken.None).ConfigureAwait(false))
                return 0;
        }

        int count = Math.Min(Math.Min(buffer.Length, _unread.Length), adapter.MaximumReadLength);
        _unread[..count].CopyTo(buffer);
        _unread = _unread[count..];
        return count;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_isDisconnected)
            throw new IOException("The connection is lost.");

        adapter.Receive(buffer);
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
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
            _isDisposed = true;
            _incoming.Writer.TryComplete(new ObjectDisposedException(nameof(SimulatedStream)));
            adapter.Release(this);
        }

        base.Dispose(disposing);
    }

    #endregion
}