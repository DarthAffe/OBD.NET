using System;
using System.IO;
using System.IO.Ports;
using System.Threading;
using System.Threading.Tasks;

namespace OBD.NET.Serial;

/// <summary>
/// Wraps the stream of a <see cref="SerialPort"/>, so that it can be closed even if the adapter doesn't accept any data.
/// </summary>
/// <param name="stream">The stream of the port. It is disposed directly and not through the port, because that would first wait for all data to be sent.</param>
/// <param name="discardOutput">Drops the data that is not sent yet.</param>
internal sealed class SerialPortStream(Stream stream, Action discardOutput) : Stream
{
    #region Properties & Fields

    private readonly Lock _closeLock = new();
    private bool _isClosed;
    private volatile bool _isDisposed;

    public override bool CanRead => !_isDisposed;
    public override bool CanWrite => !_isDisposed;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    #endregion

    #region Methods

    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return stream.Read(buffer);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return stream.Read(buffer, offset, count);
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return stream.ReadAsync(buffer, cancellationToken);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        stream.Write(buffer);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        stream.Write(buffer, offset, count);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return stream.WriteAsync(buffer, cancellationToken);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    // The port sends everything right away. Its own flush would only wait for that, without a way to end it.
    public override void Flush() { }

    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _isDisposed = true;

            // If the port is already being closed, this waits for it, so that the caller can open it again afterwards.
            lock (_closeLock)
                ClosePort();
        }

        base.Dispose(disposing);
    }

    // Closing the port can take a moment, so this doesn't happen on the thread of the caller.
    public override async ValueTask DisposeAsync()
    {
        await Task.Run(Dispose).ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    private void ClosePort()
    {
        if (_isClosed)
            return;

        _isClosed = true;
        try
        {
            // The port waits for this data when it is closed, which would take forever if the adapter doesn't accept it. This also ends a write that is still waiting.
            discardOutput();
        }
        catch
        {
            // This fails if the adapter was unplugged, but the port still has to be closed.
        }

        stream.Dispose();
    }

    #endregion
}