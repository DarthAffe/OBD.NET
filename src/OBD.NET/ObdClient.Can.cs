using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Commands;
using OBD.NET.Logging;
using OBD.NET.Protocol;

namespace OBD.NET;

public sealed partial class ObdClient
{
    #region Constants

    // How often in a row the adapter may stop without a single message before there is no point in trying again.
    private const int MaximumEmptyRounds = 3;

    #endregion

    #region Methods - CAN monitoring

    /// <summary>
    /// Listens to the messages on the CAN bus of the car until you stop, and blocks while waiting for the next one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is only useful if you know what the messages of your car mean, or want to find it out. Nothing is sent to the car, not even a confirmation of the messages.
    /// Many newer cars have a gateway that hides the internal messages from the diagnostic connector. If there are no messages, the loop just waits.
    /// </para>
    /// <para>
    /// The adapter can't do anything else at the same time. Until the loop has ended, all other methods fail with <see cref="ObdError.AdapterBusy"/>, also if they are used inside of the loop.
    /// Values that are read with <see cref="MonitorAsync(IEnumerable{Pid}, TimeSpan, CancellationToken)"/> or an <see cref="ObdMonitor"/> pause and continue afterwards.
    /// </para>
    /// <para>
    /// A busy bus has more messages than most adapters can pass on, so use filters. The adapter only has a single one, which works best if the IDs are similar.
    /// If messages were lost, the loop continues and the next message has <see cref="CanFrame.FollowsGap"/>. This also happens if the loop is too slow.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// foreach (CanFrame frame in client.MonitorCan([new CanFilter(0x1A0), new CanFilter(0x1A8)], cancellationToken))
    ///     Console.WriteLine(frame);
    /// </code>
    /// </example>
    /// <param name="filters">The messages to receive. A message has to match one of the filters. By default these are all messages.</param>
    /// <param name="cancellationToken">Ends the loop with an <see cref="OperationCanceledException"/>. Leaving the loop with <c>break</c> also works.</param>
    /// <returns>The messages, without an end.</returns>
    /// <exception cref="ObdException">The connection is lost, or the adapter can't listen. The error is <see cref="ObdError.NoData"/> if the car doesn't use CAN.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public IEnumerable<CanFrame> MonitorCan(IEnumerable<CanFilter>? filters = null, CancellationToken cancellationToken = default)
    {
        CanFilter[]? wanted = CheckCanMonitoring(filters);
        return ListenRepeatedly(wanted, cancellationToken);
    }

    /// <summary>
    /// Listens to the messages on the CAN bus of the car until you stop.
    /// </summary>
    /// <example>
    /// <code>
    /// await foreach (CanFrame frame in client.MonitorCanAsync([new CanFilter(0x1A0), new CanFilter(0x1A8)], cancellationToken))
    ///     Console.WriteLine(frame);
    /// </code>
    /// </example>
    /// <inheritdoc cref="MonitorCan"/>
    public IAsyncEnumerable<CanFrame> MonitorCanAsync(IEnumerable<CanFilter>? filters = null, CancellationToken cancellationToken = default)
    {
        CanFilter[]? wanted = CheckCanMonitoring(filters);
        return ListenRepeatedlyAsync(wanted, cancellationToken);
    }

    private CanFilter[]? CheckCanMonitoring(IEnumerable<CanFilter>? filters)
    {
        CanFilter[]? result = filters?.ToArray();
        if (result is [])
            throw new ArgumentException("There has to be at least one filter. Use null to receive all messages.", nameof(filters));

        if (!IsCan)
            throw new ObdException(ObdError.NoData, $"There are no CAN messages, because the car uses the protocol {Protocol}.");

        return result;
    }

    private IEnumerable<CanFrame> ListenRepeatedly(CanFilter[]? filters, CancellationToken cancellationToken)
    {
        CanListening listening = new(filters);
        GetResult(BeginListeningAsync(false, cancellationToken));
        try
        {
            while (true)
                yield return GetResult(ReadFrameAsync(listening, false, cancellationToken));
        }
        finally
        {
            GetResult(EndListeningAsync(listening, false));
        }
    }

    private async IAsyncEnumerable<CanFrame> ListenRepeatedlyAsync(CanFilter[]? filters, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        CanListening listening = new(filters);
        await BeginListeningAsync(true, cancellationToken).ConfigureAwait(false);
        try
        {
            while (true)
                yield return await ReadFrameAsync(listening, true, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await EndListeningAsync(listening, true).ConfigureAwait(false);
        }
    }

    // Keeping the turn until the end would block everybody else forever, including a query inside of the loop.
    private async ValueTask<bool> BeginListeningAsync(bool isAsync, CancellationToken cancellationToken)
    {
        await EnterAsync(isAsync, cancellationToken).ConfigureAwait(false);
        _isListening = true;
        _turn.Exit();
        return true;
    }

    private async ValueTask<bool> EndListeningAsync(CanListening listening, bool isAsync)
    {
        await EnterWhileListeningAsync(isAsync, CancellationToken.None).ConfigureAwait(false);
        try
        {
            if (!_isDisposed && listening.IsConfigured)
                await RestoreRequestsAsync(isAsync).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is ObdException or ObjectDisposedException or OperationCanceledException)
        {
            // The next request sets up the adapter again and reports the problem if it still exists.
        }
        finally
        {
            _isListening = false;
            _turn.Exit();
        }

        return true;
    }

    // Faster than setting up everything again, which could also include searching for the protocol. The first command interrupts the adapter.
    private async ValueTask RestoreRequestsAsync(bool isAsync)
    {
        using CancellationTokenSource timeout = new(CloseTimeout);
        foreach (string command in CanListening.GetResetCommands(Protocol))
        {
            ReadOnlyMemory<byte> answer = await SendAsync(Encoding.ASCII.GetBytes(command), SettingTimeout, isAsync, timeout.Token).ConfigureAwait(false);
            if (!IsOk(answer) || IsRestarted(Parse(answer)))
            {
                // Could be something else the adapter has sent.
                _session.RequireSynchronization();
                return;
            }
        }

        _needsSetup = false;
    }

    private async ValueTask<CanFrame> ReadFrameAsync(CanListening listening, bool isAsync, CancellationToken cancellationToken)
    {
        while (true)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            listening.Lines ??= await StartRoundAsync(listening, isAsync, cancellationToken).ConfigureAwait(false);
            if (await listening.Lines.ReadAsync(isAsync, cancellationToken).ConfigureAwait(false) is not { } line)
            {
                ObjectDisposedException.ThrowIf(_isDisposed, this);
                EndRound(listening);
                continue;
            }

            listening.HasGap |= line.FollowsGap;
            if (CanFrame.Parse(line.Text, listening.HasGap) is not { } frame)
            {
                ReadMessage(listening, line.Text);
                continue;
            }

            listening.HasMessages = true;
            if (!listening.Accepts(frame.Id))
                continue;

            listening.HasGap = false;
            return frame;
        }
    }

    // Everything that is not a complete CAN message.
    private void ReadMessage(CanListening listening, ReadOnlySpan<byte> line)
    {
        // Remote frames ask others for a message and contain no data.
        if (line.EndsWith("RTR"u8))
            return;

        if (line.SequenceEqual(Encoding.ASCII.GetBytes(CanListening.MonitorCommand)))
        {
            // The echo was turned off, so the adapter has restarted and lost the other settings too.
            if (_canDetectRestart)
            {
                listening.Error = ObdError.AdapterReset;
                EndRound(listening);
            }

            return;
        }

        if (ResponseParser.GetError(line) is not { } error)
            return;

        listening.Error = error;
        listening.HasGap = true;
    }

    // The adapter has stopped by itself. Usually it is enough to start again.
    private void EndRound(CanListening listening)
    {
        ObdError error = listening.Error ?? ObdError.UnexpectedResponse;
        listening.Lines = null;
        listening.Error = null;
        listening.HasGap = true;

        if (error == ObdError.AdapterReset)
        {
            ReportRestart();
            listening.IsConfigured = false;
        }

        if (error == ObdError.BufferFull)
        {
            ObdLog.MessagesLost(_logger);
            _options.Metrics.AddRecovery(RecoveryReason.MessagesLost);
        }
        else
            // The prompt could belong to something else, so the adapter could still be busy.
            _session.RequireSynchronization();

        listening.EmptyRoundCount = listening.HasMessages ? 0 : listening.EmptyRoundCount + 1;
        listening.HasMessages = false;
        if ((error == ObdError.UnknownCommand) || (listening.EmptyRoundCount == MaximumEmptyRounds))
            throw new ObdException(error, "The adapter can't listen to the CAN bus.");
    }

    private async ValueTask<LineQueue> StartRoundAsync(CanListening listening, bool isAsync, CancellationToken cancellationToken)
    {
        await EnterWhileListeningAsync(isAsync, cancellationToken).ConfigureAwait(false);
        try
        {
            for (int i = 0; !listening.IsConfigured; i++)
            {
                ObjectDisposedException.ThrowIf(_isDisposed, this);

                if (i == 2)
                    throw CreateRestartException();

                listening.IsConfigured = await TryPrepareListeningAsync(listening, isAsync, cancellationToken).ConfigureAwait(false);
                if (!listening.IsConfigured)
                {
                    ReportRestart();
                    _session.RequireSynchronization();
                }
            }

            ObjectDisposedException.ThrowIf(_isDisposed, this);

            byte[] command = Encoding.ASCII.GetBytes(CanListening.MonitorCommand);
            return isAsync ? await _session.ListenAsync(command, cancellationToken).ConfigureAwait(false) : _session.Listen(command, cancellationToken);
        }
        finally
        {
            _turn.Exit();
        }
    }

    // Unlike the normal setup this doesn't send anything to the car. Returns false if the adapter has restarted.
    private async ValueTask<bool> TryPrepareListeningAsync(CanListening listening, bool isAsync, CancellationToken cancellationToken)
    {
        await ResetSettingsAsync(isAsync, cancellationToken).ConfigureAwait(false);
        await SendAsync(Encoding.ASCII.GetBytes(CanListening.SilentCommand), SettingTimeout, isAsync, cancellationToken).ConfigureAwait(false);

        foreach (string command in listening.GetCommands(Protocol))
        {
            ReadOnlyMemory<byte> answer = await SendAsync(Encoding.ASCII.GetBytes(command), SettingTimeout, isAsync, cancellationToken).ConfigureAwait(false);
            if (IsRestarted(Parse(answer)))
                return false;

            if (!IsOk(answer))
            {
                // Could be something else the adapter has sent.
                _session.RequireSynchronization();
                throw CreateUnknownCommandException(command, answer);
            }
        }

        return true;
    }

    #endregion
}