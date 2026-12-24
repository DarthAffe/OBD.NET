using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Commands;
using OBD.NET.Logging;
using OBD.NET.Protocol;

namespace OBD.NET;

public sealed partial class ObdClient
{
    #region Methods - Raw commands

    /// <summary>
    /// Sends a text to the adapter without checking what it does, and blocks until the adapter has answered. Nothing protects the car or the adapter from a wrong command.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This has to be allowed with <see cref="ObdClientOptions.AllowUnrestrictedCommands"/>. The text can be a command for the adapter, for example <c>ATRV</c> or <c>STDI</c>, or a request to the car, for example <c>0105</c>.
    /// Some commands change the adapter permanently (<c>ATPP</c>, <c>ATSP</c>) or end the connection to it (<c>ATBRD</c>, <c>STBR</c>).
    /// </para>
    /// <para>
    /// If possible, use <see cref="ObdCommand{T}"/> with an <see cref="EcuAddress"/> for requests to the car. It makes sure that they only reach this ECU and reports errors as exceptions.
    /// </para>
    /// <para>
    /// The settings of the adapter stay changed until another method sends a request to the car, which sets up the adapter again. This also happens if another thread does this or values are monitored in the meantime.
    /// Before the first command the echo and the spaces are off and the headers are on.
    /// </para>
    /// <para>
    /// The command is never repeated automatically. If this fails with <see cref="ObdError.AdapterReset"/>, the adapter has lost its settings, so send all of them again before you continue.
    /// </para>
    /// </remarks>
    /// <param name="command">The text without a line break. It can only contain printable ASCII characters.</param>
    /// <param name="timeout">How long the adapter may take to answer, or <c>null</c> for <see cref="ObdClientOptions.RequestTimeout"/>.
    /// Commands that never end on their own, such as <c>ATMA</c>, always reach it. The <see cref="ObdException.Response"/> then contains what was received.</param>
    /// <param name="cancellationToken">Stops waiting. A command that was already sent is not taken back.</param>
    /// <returns>The answer without empty lines, separated by <c>\n</c>. This can also be an error of the adapter, such as <c>?</c> or <c>NO DATA</c>.</returns>
    /// <exception cref="InvalidOperationException">Unrestricted commands are not allowed by the options.</exception>
    /// <exception cref="ArgumentException">The text is empty or contains characters that are not allowed.</exception>
    /// <exception cref="ObdException">The adapter has not answered in time, has restarted, or the connection is lost.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    /// <example>
    /// <code>
    /// ObdClientOptions options = new() { AllowUnrestrictedCommands = true };
    /// using ObdClient client = ObdClient.Connect(connection, options);
    ///
    /// Console.WriteLine(client.SendRawCommand("ATDP"));      // AUTO, ISO 15765-4 (CAN 11/500)
    /// </code>
    /// </example>
    public string SendRawCommand(string command, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        => GetResult(SendRawCommandAsync(command, timeout, false, cancellationToken));

    /// <summary>
    /// Sends a text to the adapter without checking what it does and without blocking. Nothing protects the car or the adapter from a wrong command.
    /// </summary>
    /// <inheritdoc cref="SendRawCommand"/>
    public Task<string> SendRawCommandAsync(string command, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        => SendRawCommandAsync(command, timeout, true, cancellationToken).AsTask();

    private ValueTask<string> SendRawCommandAsync(string command, TimeSpan? timeout, bool isAsync, CancellationToken cancellationToken)
        => MeasureAsync(nameof(SendRawCommand), Stopwatch.GetTimestamp(), RequestTextAsync(command, timeout, isAsync, cancellationToken));

    private async ValueTask<string> RequestTextAsync(string command, TimeSpan? timeout, bool isAsync, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        if (command.AsSpan().ContainsAnyExceptInRange(' ', '~'))
            throw new ArgumentException("A command can only contain printable ASCII characters. The line break at the end is added automatically.", nameof(command));

        if (timeout is TimeSpan value)
            ObdClientOptions.CheckTimeout(value, nameof(timeout));

        if (!_options.AllowUnrestrictedCommands)
            throw new InvalidOperationException($"Raw commands are not allowed. Set {nameof(ObdClientOptions)}.{nameof(ObdClientOptions.AllowUnrestrictedCommands)} to turn them on.");

        await EnterAsync(isAsync, cancellationToken).ConfigureAwait(false);
        try
        {
            RawCommand raw = new(command);
            await PrepareRawCommandAsync(raw, isAsync, cancellationToken).ConfigureAwait(false);
            return await ExecuteRawCommandAsync(raw, timeout ?? _options.RequestTimeout, isAsync, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _turn.Exit();
        }
    }

    // Makes sure that the adapter has the settings the app expects: the ones of the library, or its own ones from an earlier raw command.
    private async ValueTask PrepareRawCommandAsync(RawCommand command, bool isAsync, CancellationToken cancellationToken)
    {
        for (int i = 0; i < 2; i++)
        {
            if (_hasCustomSettings)
            {
                // Without its settings the command could reach the wrong ECU, and only the app knows them.
                if (!await HasRestartedAsync(isAsync, cancellationToken).ConfigureAwait(false))
                    return;

                _hasCustomSettings = false;
                throw new ObdException(ObdError.AdapterReset, "The adapter has restarted and lost its settings. The command was not sent.");
            }

            if (_needsSetup)
            {
                if (command.IsRequest)
                    await SetUpAsync(isAsync, cancellationToken).ConfigureAwait(false);
                else
                {
                    // Commands for the adapter also have to work if the car doesn't respond.
                    await ResetSettingsAsync(isAsync, cancellationToken).ConfigureAwait(false);
                    await SendSettingAsync(Encoding.ASCII.GetBytes($"ATTP{(int)Protocol:X}"), isAsync, cancellationToken).ConfigureAwait(false);
                }
            }
            else if (await HasRestartedAsync(isAsync, cancellationToken).ConfigureAwait(false))
                continue;

            // The last query could have selected a single ECU.
            if (await TrySelectEcuAsync(null, isAsync, cancellationToken).ConfigureAwait(false))
                return;

            ReportRestart();
            _session.RequireSynchronization();
        }

        throw CreateRestartException();
    }

    private async ValueTask<string> ExecuteRawCommandAsync(RawCommand command, TimeSpan timeout, bool isAsync, CancellationToken cancellationToken)
    {
        // Ends commands that have waited for their turn.
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        // From here on nobody knows the settings anymore, even if the command fails.
        if (!command.IsRequest)
        {
            _hasCustomSettings = true;
            _needsSetup = true;
        }

        ReadOnlyMemory<byte> answer = await SendAsync(command.Data, timeout, isAsync, cancellationToken).ConfigureAwait(false);

        ObdError? error = Parse(answer).Error;
        if ((_canDetectRestart && _session.HasEchoed) || ((error == ObdError.AdapterReset) && !command.ReturnsVersion))
        {
            ReportRestart();
            _hasCustomSettings = false;
            _session.RequireSynchronization();
            throw new ObdException(ObdError.AdapterReset, "The adapter has restarted and lost its settings. The command could have been executed anyway.", Encoding.Latin1.GetString(answer.Span));
        }

        // It is also possible that the app has turned off the echo again.
        _canDetectRestart = !command.TurnsOnEcho && !_session.HasEchoed;

        // Closing the connection to the car would wake up the adapter again.
        if (command.IsSleep)
            _isResponding = false;

        if (command.IsRequest && !_hasCustomSettings)
            CheckIfCarIsLost(error);

        return string.Join('\n', Encoding.Latin1.GetString(answer.Span).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    #endregion

    #region Classes

    private sealed class RawCommand
    {
        #region Properties & Fields

        private readonly string _text;

        /// <summary>
        /// Gets the characters to send.
        /// </summary>
        public byte[] Data { get; }

        /// <summary>
        /// Gets a value indicating whether the adapter passes the command on to the car. Everything else can change the settings of the adapter.
        /// </summary>
        public bool IsRequest => _text.All(char.IsAsciiHexDigit);

        /// <summary>
        /// Gets a value indicating whether the adapter repeats the commands afterwards.
        /// </summary>
        public bool TurnsOnEcho => _text is "ATE1" or "ATD" or "ATZ" or "ATWS";

        /// <summary>
        /// Gets a value indicating whether the answer can contain the text the adapter also sends when it starts.
        /// </summary>
        public bool ReturnsVersion => _text is "ATI" or "ATZ" or "ATWS" || _text.StartsWith("AT@", StringComparison.Ordinal);

        /// <summary>
        /// Gets a value indicating whether the adapter goes to sleep. Every other command wakes it up.
        /// </summary>
        public bool IsSleep => (_text == "ATLP") || _text.StartsWith("STSLEEP", StringComparison.Ordinal);

        #endregion

        #region Constructors

        public RawCommand(string command)
        {
            // The adapter ignores spaces and the case.
            this._text = command.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
            this.Data = Encoding.ASCII.GetBytes(command.Trim());
        }

        #endregion
    }

    #endregion
}