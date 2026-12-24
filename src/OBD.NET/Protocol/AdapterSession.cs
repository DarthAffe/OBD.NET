using System;
using System.Buffers;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using OBD.NET.Logging;

namespace OBD.NET.Protocol;

/// <summary>
/// Sends commands to the adapter, one at a time, and collects the answers.
/// </summary>
/// <remarks>
/// <para>
/// A single loop reads from the stream for as long as the session exists, because on Windows a waiting read of a serial port can't be cancelled.
/// Requests never read themselves, they wait for the loop to complete their answer. Synchronous callers block on it, asynchronous callers await it.
/// The loop has its own thread, so that synchronous callers get their answer even if the app blocks all threads of the thread pool.
/// </para>
/// <para>
/// The adapter sends exactly one prompt per command, and nothing else tells which command an answer belongs to. If a request ends without its prompt,
/// the next one therefore makes sure that the adapter is idle before it sends its command. See <see cref="SessionState"/>.
/// </para>
/// </remarks>
internal sealed class AdapterSession : IDisposable, IAsyncDisposable
{
    #region Constants

    private const byte Prompt = (byte)'>';
    private const byte CarriageReturn = (byte)'\r';

    private const int MaximumQuietChecks = 10;

    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan InterruptTimeout = TimeSpan.FromSeconds(1);

    // Long enough for an adapter that is just starting.
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan QuietTime = TimeSpan.FromMilliseconds(200);

    // Any character stops a busy adapter, but an idle one ignores spaces. A carriage return would repeat the last command.
    private static readonly byte[] Interrupt = [(byte)' '];

    // Asks for the version, which changes nothing. The space is there in case the adapter is busy.
    private static readonly byte[] Probe = [.. " ATI\r"u8];

    #endregion

    #region Properties & Fields

    private readonly Stream _stream;
    private readonly ILogger _logger;

    // Closes the connection if a write hangs, because that is the only way to end it.
    private readonly Timer _writeWatchdog;

    // Held for the whole duration of a request, so that the next command is only sent after the prompt.
    private readonly SemaphoreSlim _turn = new(1, 1);

    // Held while the stream is being closed, so that everybody who closes it waits until it is done.
    private readonly Lock _closeLock = new();

    // Protects everything below, which is used by the requests and the read loop.
    private readonly Lock _lock = new();
    private readonly ArrayBufferWriter<byte> _received = new();
    private TaskCompletionSource<ReadOnlyMemory<byte>>? _pending;
    private LineQueue? _lines;
    private SessionState _state = SessionState.Unknown;
    private Exception? _error;
    private bool _isDisposed;

    /// <summary>
    /// Gets a value indicating whether the adapter has repeated the last command. If the echo was turned off, this means that the adapter has restarted and lost its settings.
    /// </summary>
    public bool HasEchoed { get; private set; }

    /// <summary>
    /// Gets the metrics that count how often the adapter had to be interrupted.
    /// </summary>
    public ObdMetrics Metrics { get; init; } = ObdMetrics.Default;

    private SessionState State
    {
        get
        {
            lock (_lock)
                return _state;
        }
        set
        {
            lock (_lock)
                _state = value;
        }
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Starts a session.
    /// </summary>
    /// <param name="stream">The connection to the adapter. The session disposes it.</param>
    /// <param name="logger">Shows what happens. It is called from several threads and must not throw.</param>
    public AdapterSession(Stream stream, ILogger logger)
    {
        this._stream = stream;
        this._logger = logger;
        this._writeWatchdog = new Timer(_ => Fail(new TimeoutException("The adapter does not accept any data.")));

        new Thread(Read) { IsBackground = true, Name = "OBD.NET" }.Start();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Sends a command and blocks until the adapter has answered.
    /// </summary>
    /// <param name="command">The command, without the carriage return at the end.</param>
    /// <param name="timeout">How long the adapter may take to answer. Waiting for other requests and for an adapter that is still busy doesn't count.</param>
    /// <param name="cancellationToken">Stops waiting. A command that was already sent is not taken back.</param>
    /// <returns>Everything the adapter sent up to the prompt, without the echo of the command.</returns>
    /// <exception cref="ObdException">The adapter has not answered in time, or the connection is lost.</exception>
    /// <exception cref="ObjectDisposedException">The session is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public ReadOnlyMemory<byte> Send(ReadOnlySpan<byte> command, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        byte[] request = CreateRequest(command);

        _turn.Wait(cancellationToken);
        try
        {
            Synchronize(cancellationToken);

            long start = Stopwatch.GetTimestamp();
            return GetAnswer(Exchange(request, timeout, cancellationToken), request, start);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// Sends a command and waits for the answer without blocking.
    /// </summary>
    /// <inheritdoc cref="Send"/>
    public Task<ReadOnlyMemory<byte>> SendAsync(ReadOnlySpan<byte> command, TimeSpan timeout, CancellationToken cancellationToken = default)
        => SendRequestAsync(CreateRequest(command), timeout, cancellationToken);

    private async Task<ReadOnlyMemory<byte>> SendRequestAsync(byte[] request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await SynchronizeAsync(cancellationToken).ConfigureAwait(false);

            long start = Stopwatch.GetTimestamp();
            return GetAnswer(await ExchangeAsync(request, timeout, cancellationToken).ConfigureAwait(false), request, start);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// Sends a command the adapter answers until it is interrupted, which is done by the next command. Blocks until it is sent.
    /// </summary>
    /// <param name="command">The command, without the carriage return at the end.</param>
    /// <param name="cancellationToken">Stops waiting for other requests.</param>
    /// <returns>The lines the adapter sends. They end when the adapter stops by itself or gets another command.</returns>
    /// <exception cref="ObdException">The adapter doesn't respond, or the connection is lost.</exception>
    /// <exception cref="ObjectDisposedException">The session is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public LineQueue Listen(ReadOnlySpan<byte> command, CancellationToken cancellationToken = default)
    {
        byte[] request = CreateRequest(command);

        _turn.Wait(cancellationToken);
        try
        {
            Synchronize(cancellationToken);

            LineQueue lines = BeginListening();
            Write(request);
            return lines;
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// Sends a command the adapter answers until it is interrupted, which is done by the next command.
    /// </summary>
    /// <inheritdoc cref="Listen"/>
    public Task<LineQueue> ListenAsync(ReadOnlySpan<byte> command, CancellationToken cancellationToken = default) => ListenAsync(CreateRequest(command), cancellationToken);

    private async Task<LineQueue> ListenAsync(byte[] request, CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await SynchronizeAsync(cancellationToken).ConfigureAwait(false);

            LineQueue lines = BeginListening();
            await WriteAsync(request).ConfigureAwait(false);
            return lines;
        }
        finally
        {
            _turn.Release();
        }
    }

    // This has to happen before anything is written, because the first line can arrive before the write returns.
    private LineQueue BeginListening()
    {
        lock (_lock)
        {
            ThrowIfClosed();

            _state = SessionState.Listening;
            return _lines = new LineQueue();
        }
    }

    private static byte[] CreateRequest(ReadOnlySpan<byte> command)
    {
        // A control character could end the command early, and the adapter would answer twice.
        if (command.IsEmpty || command.ContainsAnyExceptInRange((byte)' ', (byte)'~'))
            throw new ArgumentException("A command needs at least one character and can only contain printable ASCII characters.", nameof(command));

        return [.. command, CarriageReturn];
    }

    private ReadOnlyMemory<byte> GetAnswer(ExchangeResult result, ReadOnlySpan<byte> request, long start)
    {
        // The echo of an interrupt can precede the one of the command.
        ReadOnlyMemory<byte> answer = result.Data.TrimStart((byte)' ');
        HasEchoed = answer.Span.StartsWith(request);
        if (HasEchoed)
            answer = answer[request.Length..];

        ReadOnlySpan<byte> command = request[..^1];
        long elapsedMilliseconds = (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (result.IsComplete)
        {
            ObdLog.CommandAnswered(_logger, command, elapsedMilliseconds);
            return answer;
        }

        ObdLog.CommandTimedOut(_logger, command, elapsedMilliseconds);
        throw CreateTimeoutException($"The adapter has not answered the command '{Encoding.ASCII.GetString(command)}' in time.", answer);
    }

    #endregion

    #region Methods - Synchronization

    /// <summary>
    /// Makes the next request check that the adapter is idle. Use this if an answer doesn't fit, because the real one could still arrive.
    /// </summary>
    public void RequireSynchronization() => State = SessionState.Unknown;

    // Makes sure that the next prompt belongs to the next command.
    private void Synchronize(CancellationToken cancellationToken)
    {
        ThrowIfClosed();

        if (NeedsInterrupt())
            Exchange(Interrupt, InterruptTimeout, cancellationToken);

        if (State == SessionState.Ready)
            return;

        ObdLog.Synchronizing(_logger);
        ExchangeResult probe = Exchange(Probe, ProbeTimeout, cancellationToken);
        if (!probe.IsComplete)
            throw CreateTimeoutException("The adapter does not respond.", probe.Data);

        // This prompt could also be from a startup banner or an earlier command, so there may be more.
        for (int i = 0; i < MaximumQuietChecks; i++)
            if (Exchange([], QuietTime, cancellationToken).IsQuiet)
            {
                State = SessionState.Ready;
                return;
            }

        throw CreateTimeoutException("The adapter does not stop sending data.", default);
    }

    // The same as above for asynchronous callers.
    private async Task SynchronizeAsync(CancellationToken cancellationToken)
    {
        ThrowIfClosed();

        if (NeedsInterrupt())
            await ExchangeAsync(Interrupt, InterruptTimeout, cancellationToken).ConfigureAwait(false);

        if (State == SessionState.Ready)
            return;

        ObdLog.Synchronizing(_logger);
        ExchangeResult probe = await ExchangeAsync(Probe, ProbeTimeout, cancellationToken).ConfigureAwait(false);
        if (!probe.IsComplete)
            throw CreateTimeoutException("The adapter does not respond.", probe.Data);

        for (int i = 0; i < MaximumQuietChecks; i++)
            if ((await ExchangeAsync([], QuietTime, cancellationToken).ConfigureAwait(false)).IsQuiet)
            {
                State = SessionState.Ready;
                return;
            }

        throw CreateTimeoutException("The adapter does not stop sending data.", default);
    }

    private bool NeedsInterrupt()
    {
        SessionState state = State;
        if (state != SessionState.PromptMissing)
            return state == SessionState.Listening;

        ObdLog.Interrupting(_logger);
        Metrics.AddRecovery(RecoveryReason.AnswerMissing);
        return true;
    }

    #endregion

    #region Methods - Exchange

    // Writes the data, if there is any, and collects everything up to the next prompt or the timeout.
    private ExchangeResult Exchange(byte[] data, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Task<ReadOnlyMemory<byte>> answer = BeginExchange(data);
        ReadOnlyMemory<byte> received;
        try
        {
            if (data.Length > 0)
                Write(data);

            answer.Wait(timeout, cancellationToken);
        }
        catch (AggregateException)
        {
            // The answer has failed, which is handled below.
        }
        finally
        {
            received = EndExchange();
        }

        return answer.IsCompleted ? new ExchangeResult(true, answer.GetAwaiter().GetResult()) : new ExchangeResult(false, received);
    }

    // The same as above for asynchronous callers.
    private async Task<ExchangeResult> ExchangeAsync(byte[] data, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Task<ReadOnlyMemory<byte>> answer = BeginExchange(data);
        ReadOnlyMemory<byte> received;
        try
        {
            if (data.Length > 0)
                await WriteAsync(data).ConfigureAwait(false);

            await ((Task)answer.WaitAsync(timeout, cancellationToken)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        finally
        {
            received = EndExchange();
        }

        if (answer.IsCompleted)
            return new ExchangeResult(true, await answer.ConfigureAwait(false));

        cancellationToken.ThrowIfCancellationRequested();
        return new ExchangeResult(false, received);
    }

    // This has to happen before anything is written, because the answer can arrive before the write returns.
    private Task<ReadOnlyMemory<byte>> BeginExchange(byte[] data)
    {
        lock (_lock)
        {
            ThrowIfClosed();

            // Nobody listens anymore. What still arrives belongs to this exchange.
            _lines?.Complete();
            _lines = null;

            // The missing prompt has arrived in the meantime. An idle adapter doesn't react to the interrupt, so there won't be another one.
            if ((data == Interrupt) && (_state == SessionState.Ready))
                return Task.FromResult<ReadOnlyMemory<byte>>(default);

            _received.ResetWrittenCount();
            _pending = new TaskCompletionSource<ReadOnlyMemory<byte>>(TaskCreationOptions.RunContinuationsAsynchronously);
            return _pending.Task;
        }
    }

    // Returns what has arrived if there was no prompt.
    private ReadOnlyMemory<byte> EndExchange()
    {
        lock (_lock)
        {
            if (_pending == null)
                return default;

            _pending = null;

            // Only after a regular command it is certain that exactly one prompt is missing.
            _state = _state == SessionState.Ready ? SessionState.PromptMissing : SessionState.Unknown;

            return _received.WrittenSpan.ToArray();
        }
    }

    // Can't be cancelled, because nobody would know how much of the command has reached the adapter.
    private void Write(byte[] data)
    {
        ObdLog.Sent(_logger, data);

        _writeWatchdog.Change(WriteTimeout, Timeout.InfiniteTimeSpan);
        try
        {
            _stream.Write(data);
            _stream.Flush();
        }
        catch (Exception exception)
        {
            Fail(exception);
            throw CreateClosedException();
        }
        finally
        {
            _writeWatchdog.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    // The same as above for asynchronous callers.
    private async Task WriteAsync(byte[] data)
    {
        ObdLog.Sent(_logger, data);

        _writeWatchdog.Change(WriteTimeout, Timeout.InfiniteTimeSpan);
        try
        {
            await _stream.WriteAsync(data).ConfigureAwait(false);
            await _stream.FlushAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            Fail(exception);
            throw CreateClosedException();
        }
        finally
        {
            _writeWatchdog.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    #endregion

    #region Methods - Reading

    private void Read()
    {
        try
        {
            byte[] buffer = new byte[1024];
            int count;
            while ((count = _stream.Read(buffer)) > 0)
            {
                // Before anybody can react to it, so that the log has the right order.
                ObdLog.Received(_logger, buffer.AsSpan(0, count));
                Receive(buffer.AsSpan(0, count));
            }

            Fail(new EndOfStreamException());
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    private void Receive(ReadOnlySpan<byte> data)
    {
        lock (_lock)
        {
            foreach (byte value in data)
            {
                if (value == Prompt)
                {
                    _pending?.TrySetResult(_received.WrittenSpan.ToArray());
                    _pending = null;
                    _lines?.Complete();

                    // Late, but the adapter is idle now.
                    if (_state is SessionState.PromptMissing or SessionState.Listening)
                        _state = SessionState.Ready;
                }
                // Data nobody has asked for is dropped. The datasheet also warns that the adapter may insert zeros that don't belong to the answer.
                else if (value != 0)
                {
                    if (_lines != null)
                        _lines.Add(value);
                    else if (_pending != null)
                        _received.Write([value]);
                }
            }
        }
    }

    #endregion

    #region Methods - Closing

    /// <summary>
    /// Closes the connection. Requests that are still waiting fail.
    /// </summary>
    public void Dispose()
    {
        BeginDispose();
        CloseStream();
    }

    /// <summary>
    /// Closes the connection without blocking. Requests that are still waiting fail.
    /// </summary>
    /// <returns>A task that ends when the connection is closed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (BeginDispose())
        {
            // Another thread may still be closing the lost connection. This waits for it without blocking the caller.
            await Task.Run(CloseStream).ConfigureAwait(false);
            return;
        }

        try
        {
            await _stream.DisposeAsync().ConfigureAwait(false);
        }
        catch
        {
            // See CloseStream.
        }
    }

    // Returns whether the connection was already lost.
    private bool BeginDispose()
    {
        bool isLost;
        lock (_lock)
        {
            isLost = _error != null;
            _isDisposed = true;
            FailPending();
        }

        _writeWatchdog.Dispose();
        return isLost;
    }

    // The connection is lost. There is no way to continue with this session, so it also gives the port free.
    private void Fail(Exception error)
    {
        bool isDisposed;
        bool isNew;
        lock (_lock)
        {
            isDisposed = _isDisposed;
            isNew = !isDisposed && (_error == null);
            _error ??= error;
        }

        // Closing the stream also ends the read loop, but only the first error is the reason.
        if (isNew)
            ObdLog.ConnectionLost(_logger, error);

        // Before the requests fail, so that the app can connect again right away. A disposed session is closed by whoever has disposed it.
        if (!isDisposed)
            CloseStream();

        lock (_lock)
            FailPending();
    }

    private void FailPending()
    {
        _lines?.Fail(CreateClosedException());
        _lines = null;

        if ((_pending == null) || !_pending.TrySetException(CreateClosedException()))
            return;

        // Marks the exception as observed, because nobody waits for the answer if already the write has failed.
        _ = _pending.Task.Exception;
    }

    private void CloseStream()
    {
        lock (_closeLock)
            try
            {
                _stream.Dispose();
            }
            catch
            {
                // Some streams throw when the adapter was unplugged. The connection is gone either way.
            }
    }

    private void ThrowIfClosed()
    {
        lock (_lock)
            if (_isDisposed || (_error != null))
                throw CreateClosedException();
    }

    private Exception CreateClosedException()
    {
        lock (_lock)
            return _isDisposed ? new ObjectDisposedException(typeof(ObdClient).FullName) : new ObdException(ObdError.ConnectionLost, "The connection to the adapter is lost.", innerException: _error);
    }

    private static ObdException CreateTimeoutException(string message, ReadOnlyMemory<byte> received)
        => new(ObdError.Timeout, message, received.IsEmpty ? null : Encoding.Latin1.GetString(received.Span));

    #endregion

    #region Classes

    private enum SessionState
    {
        /// <summary>
        /// The adapter could be idle, busy, starting or gone. Any number of prompts can still arrive.
        /// </summary>
        Unknown,

        /// <summary>
        /// The last command was not answered in time. Exactly one prompt is missing.
        /// </summary>
        PromptMissing,

        /// <summary>
        /// The adapter sends lines until it is interrupted or stops by itself. Exactly one prompt is missing.
        /// </summary>
        Listening,

        /// <summary>
        /// The adapter waits for a command.
        /// </summary>
        Ready
    }

    private readonly record struct ExchangeResult(bool IsComplete, ReadOnlyMemory<byte> Data)
    {
        public bool IsQuiet => !IsComplete && Data.IsEmpty;
    }

    #endregion
}