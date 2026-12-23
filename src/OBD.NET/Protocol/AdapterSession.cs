using System;
using System.Buffers;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace OBD.NET.Protocol;

/// <summary>
/// Sends commands to the adapter, one at a time, and collects the answers.
/// </summary>
/// <remarks>
/// A single loop reads from the stream for as long as the session exists, because on Windows a waiting read of a serial port can't be cancelled.
/// Requests never read themselves, they wait for the loop to complete their answer. Synchronous callers block on it, asynchronous callers await it.
/// </remarks>
internal sealed class AdapterSession : IDisposable, IAsyncDisposable
{
    #region Constants

    private const byte Prompt = (byte)'>';
    private const byte CarriageReturn = (byte)'\r';

    #endregion

    #region Properties & Fields

    private readonly Stream _stream;

    // Held for the whole duration of a request, so that the next command is only sent after the prompt.
    private readonly SemaphoreSlim _turn = new(1, 1);

    // Protects everything below, which is used by the requests and the read loop.
    private readonly Lock _lock = new();
    private readonly ArrayBufferWriter<byte> _received = new();
    private TaskCompletionSource<ReadOnlyMemory<byte>>? _pending;
    private Exception? _error;
    private bool _isDisposed;

    #endregion

    #region Constructors

    /// <summary>
    /// Starts a session.
    /// </summary>
    /// <param name="stream">The connection to the adapter. The session disposes it.</param>
    public AdapterSession(Stream stream)
    {
        this._stream = stream;

        _ = Task.Run(ReadAsync);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sends a command and blocks until the adapter has answered.
    /// </summary>
    /// <param name="command">The command, without the carriage return at the end.</param>
    /// <returns>Everything the adapter sent up to the prompt, without the echo of the command.</returns>
    public ReadOnlyMemory<byte> Send(ReadOnlySpan<byte> command)
    {
        byte[] request = CreateRequest(command);

        _turn.Wait();
        try
        {
            Task<ReadOnlyMemory<byte>> answer = BeginRequest();

            _stream.Write(request);
            _stream.Flush();

            return RemoveEcho(answer.GetAwaiter().GetResult(), request);
        }
        finally
        {
            EndRequest();
            _turn.Release();
        }
    }

    /// <summary>
    /// Sends a command and waits for the answer without blocking.
    /// </summary>
    /// <param name="command">The command, without the carriage return at the end.</param>
    /// <returns>Everything the adapter sent up to the prompt, without the echo of the command.</returns>
    public Task<ReadOnlyMemory<byte>> SendAsync(ReadOnlySpan<byte> command) => SendRequestAsync(CreateRequest(command));

    private async Task<ReadOnlyMemory<byte>> SendRequestAsync(byte[] request)
    {
        await _turn.WaitAsync().ConfigureAwait(false);
        try
        {
            Task<ReadOnlyMemory<byte>> answer = BeginRequest();

            await _stream.WriteAsync(request).ConfigureAwait(false);
            await _stream.FlushAsync().ConfigureAwait(false);

            return RemoveEcho(await answer.ConfigureAwait(false), request);
        }
        finally
        {
            EndRequest();
            _turn.Release();
        }
    }

    private static byte[] CreateRequest(ReadOnlySpan<byte> command)
    {
        // A control character could end the command early, and the adapter would answer twice.
        if (command.IsEmpty || command.ContainsAnyExceptInRange((byte)' ', (byte)'~'))
            throw new ArgumentException("A command needs at least one character and can only contain printable ASCII characters.", nameof(command));

        return [.. command, CarriageReturn];
    }

    // This has to happen before the command is written, because the answer can arrive before the write returns.
    private Task<ReadOnlyMemory<byte>> BeginRequest()
    {
        lock (_lock)
        {
            if (_isDisposed || (_error != null))
                throw CreateException();

            _received.ResetWrittenCount();
            _pending = new TaskCompletionSource<ReadOnlyMemory<byte>>(TaskCreationOptions.RunContinuationsAsynchronously);
            return _pending.Task;
        }
    }

    private void EndRequest()
    {
        lock (_lock)
            _pending = null;
    }

    private static ReadOnlyMemory<byte> RemoveEcho(ReadOnlyMemory<byte> answer, ReadOnlySpan<byte> request) => answer.Span.StartsWith(request) ? answer[request.Length..] : answer;

    private async Task ReadAsync()
    {
        Exception error;
        try
        {
            byte[] buffer = new byte[1024];
            int count;
            while ((count = await _stream.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                Receive(buffer.AsSpan(0, count));

            error = new EndOfStreamException();
        }
        catch (Exception exception)
        {
            error = exception;
        }

        lock (_lock)
        {
            _error = error;
            _pending?.TrySetException(CreateException());
        }
    }

    private void Receive(ReadOnlySpan<byte> data)
    {
        lock (_lock)
        {
            foreach (byte value in data)
            {
                // Nobody has asked for this.
                if (_pending == null)
                    return;

                if (value == Prompt)
                {
                    _pending.TrySetResult(_received.WrittenSpan.ToArray());
                    _pending = null;
                }
                // The datasheet warns that the adapter may insert zeros that don't belong to the answer.
                else if (value != 0)
                    _received.Write([value]);
            }
        }
    }

    private Exception CreateException() => _isDisposed ? new ObjectDisposedException(nameof(AdapterSession)) : new IOException("The connection to the adapter is lost.", _error);

    /// <summary>
    /// Closes the connection. A request that is still waiting fails.
    /// </summary>
    public void Dispose()
    {
        Close();
        _stream.Dispose();
    }

    /// <summary>
    /// Closes the connection without blocking. A request that is still waiting fails.
    /// </summary>
    /// <returns>A task that ends when the connection is closed.</returns>
    public ValueTask DisposeAsync()
    {
        Close();
        return _stream.DisposeAsync();
    }

    private void Close()
    {
        lock (_lock)
        {
            _isDisposed = true;
            _pending?.TrySetException(CreateException());
        }
    }

    #endregion
}