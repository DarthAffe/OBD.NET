using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Combines the two streams of an Android socket and makes sure that closing ends every waiting call.
/// </summary>
/// <param name="input">The stream to read from.</param>
/// <param name="output">The stream to write to.</param>
/// <param name="close">Closes the socket. Android then ends all calls that are still waiting.</param>
internal sealed class AndroidStream(Stream input, Stream output, Action close) : Stream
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

    public override int Read(byte[] buffer, int offset, int count)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return input.Read(buffer, offset, count);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        output.Write(buffer, offset, count);
    }

    // Android has no asynchronous calls for this. A call that has started can only be ended by closing the stream.
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => new(Task.Run(() => Read(buffer.Span), cancellationToken));

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => new(Task.Run(() => Write(buffer.Span), cancellationToken));

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    // Android sends everything right away, so there is nothing to wait for.
    public override void Flush() { }

    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _isDisposed = true;

            // If the socket is already being closed, this waits for it, so that the caller can connect again afterwards.
            lock (_closeLock)
                CloseSocket();
        }

        base.Dispose(disposing);
    }

    // Closing the socket can take a moment, so this doesn't happen on the thread of the caller.
    public override async ValueTask DisposeAsync()
    {
        await Task.Run(Dispose).ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    private void CloseSocket()
    {
        if (_isClosed)
            return;

        _isClosed = true;
        try
        {
            // The two streams are not disposed: another thread can still be using them.
            close();
        }
        catch
        {
            // The connection is gone anyway. While connecting, this runs on a timer, where an exception would end the app.
        }
    }

    #endregion
}