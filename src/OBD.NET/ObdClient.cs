using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using OBD.NET.Commands;
using OBD.NET.Connections;
using OBD.NET.Logging;
using OBD.NET.Protocol;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET;

/// <summary>
/// Reads data from a car through an ELM327 compatible adapter.
/// </summary>
/// <remarks>
/// <para>
/// All methods can be called from several threads at the same time. The adapter handles one request after the other.
/// </para>
/// <para>
/// By default only services that read data are allowed. <see cref="ObdClientOptions.AllowClearTroubleCodes"/> turns on <see cref="ClearTroubleCodes"/>,
/// and <see cref="ObdClientOptions.AllowUnrestrictedCommands"/> all other services and <see cref="SendRawCommand"/>.
/// </para>
/// <para>
/// If the adapter restarts, for example because the engine was started, the client sets it up again and repeats the request.
/// After an <see cref="ObdError.ConnectionLost"/> the client can't be used anymore, so dispose it and connect again.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using ObdClient client = ObdClient.Connect(connection);
///
/// Speed speed = client.Query(Pids.VehicleSpeed).Value;
/// Console.WriteLine(speed.KilometersPerHour);
/// </code>
/// </example>
public sealed partial class ObdClient : IDisposable, IAsyncDisposable
{
    #region Constants

    /// <summary>
    /// The name of the <see cref="System.Diagnostics.Metrics.Meter"/> that shows how well the connection works. Tools such as <c>dotnet-counters</c> and OpenTelemetry can read it.
    /// </summary>
    /// <remarks>
    /// <para>It is shared by all clients and contains no data from the car. Nothing is measured while nobody listens.</para>
    /// <list type="table">
    /// <item><term><c>obd.client.operations</c></term><description>The number of completed operations.</description></item>
    /// <item><term><c>obd.client.operation.duration</c></term><description>How many seconds they took, including the time they waited for others.</description></item>
    /// <item><term><c>obd.client.recoveries</c></term><description>
    /// The number of problems the client has dealt with itself. The tag <c>obd.recovery.reason</c> is <c>AnswerMissing</c> after a timeout or cancelling, <c>AdapterRestarted</c>, <c>CarLost</c>, or <c>MessagesLost</c> while listening to the CAN bus.
    /// </description></item>
    /// </list>
    /// <para>
    /// The tag <c>obd.operation.name</c> is the name of the method, for example <c>Query</c>. This is also used for <c>TryQuery</c>, and <c>QueryMany</c> includes monitoring.
    /// If an operation has failed, the tag <c>error.type</c> contains the <see cref="ObdError"/>, or the type of the exception if the connection could not be opened.
    /// Cancelled operations are not included.
    /// </para>
    /// </remarks>
    public const string MeterName = "OBD.NET";

    private const int PidCount = PidSupport.PidCount;
    private const int PidsPerBlock = 0x20;

    private const byte ManufacturerDataService = 0x22;

    private static readonly TimeSpan SettingTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(1);

    private static readonly byte[] DefaultsCommand = [.. "ATD"u8];
    private static readonly byte[] HeadersCommand = [.. "ATH1"u8];
    private static readonly byte[] ProtocolCommand = [.. "ATDPN"u8];
    private static readonly byte[] CloseCommand = [.. "ATPC"u8];

    // No echo, line feeds, spaces and data lengths, which makes the answers shorter. The last one keeps the adapter from saving the protocol in its permanent memory.
    // Some adapters don't know all of them, but the answers can be read anyway.
    private static readonly byte[][] OptionalCommands = [[.. "ATE0"u8], [.. "ATL0"u8], [.. "ATS0"u8], [.. "ATD0"u8], [.. "ATM0"u8]];

    #endregion

    #region Properties & Fields

    private readonly AdapterSession _session;
    private readonly ObdClientOptions _options;
    private readonly ILogger _logger;
    private readonly string _connectionName;

    // Protects everything below. It is held for the whole duration of a request, including setting up the adapter.
    private readonly TurnQueue _turn = new();
    private readonly PidSupport _pidSupport = new();
    private readonly Dictionary<uint, PidSupport> _ecuPidSupport = [];
    private int _nextSupportedBlock;
    private Pid[]? _supportedPids;
    private SensorScale _scale;
    private readonly AnswerCounter _answerCounter;
    private bool _canLimitAnswers = true;
    private bool _needsSetup = true;
    private bool _canDetectRestart;
    private bool _isResponding;

    // The app has changed settings of the adapter with a raw command. This is only possible together with _needsSetup.
    private bool _hasCustomSettings;

    // Between its commands the one who listens to the CAN bus doesn't hold the turn.
    private bool _isListening;

    // The ECU the adapter currently sends requests to, or null for all of them.
    private EcuAddress? _target;

    private volatile bool _isDisposed;

    /// <summary>
    /// Gets the protocol the car uses. This is never <see cref="ObdProtocol.Automatic"/>.
    /// </summary>
    public ObdProtocol Protocol { get; private set; }

    private bool IsCan => Protocol >= ObdProtocol.Can11Bit500K;

    #endregion

    #region Constructors

    private ObdClient(Stream stream, string connectionName, ObdClientOptions options, ILogger logger)
    {
        this._session = new AdapterSession(stream, logger) { Metrics = options.Metrics };
        this._connectionName = connectionName;
        this._options = options;
        this._logger = logger;
        this._answerCounter = new AnswerCounter(options.TimeProvider);
    }

    #endregion

    #region Methods - Connecting

    /// <summary>
    /// Connects to the adapter and the car, and blocks until both have answered. The ignition has to be on.
    /// </summary>
    /// <remarks>
    /// This also asks which PIDs from 01 to 60 the car supports, and reads <see cref="Pids.SensorMaximums"/> and <see cref="Pids.MassAirFlowMaximum"/> if it does.
    /// They tell how the car scales the values of some sensors, which is then considered by all queries.
    /// </remarks>
    /// <param name="connection">Tells how to reach the adapter.</param>
    /// <param name="options">The settings, or <c>null</c> to use the default ones.</param>
    /// <param name="cancellationToken">Stops connecting. Opening the connection itself can't be interrupted.</param>
    /// <returns>The client. Dispose it to close the connection.</returns>
    /// <exception cref="ObdException">The adapter or the car does not answer.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    /// <exception cref="Exception">The connection to the adapter can't be opened. The type depends on the kind of connection.</exception>
    public static ObdClient Connect(ObdConnection connection, ObdClientOptions? options = null, CancellationToken cancellationToken = default)
        => GetResult(ConnectAsync(connection, options, false, cancellationToken));

    /// <summary>
    /// Connects to the adapter and the car without blocking. The ignition has to be on.
    /// </summary>
    /// <param name="connection">Tells how to reach the adapter.</param>
    /// <param name="options">The settings, or <c>null</c> to use the default ones.</param>
    /// <param name="cancellationToken">Stops connecting.</param>
    /// <inheritdoc cref="Connect"/>
    public static Task<ObdClient> ConnectAsync(ObdConnection connection, ObdClientOptions? options = null, CancellationToken cancellationToken = default)
        => ConnectAsync(connection, options, true, cancellationToken).AsTask();

    private static async ValueTask<ObdClient> ConnectAsync(ObdConnection connection, ObdClientOptions? options, bool isAsync, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        cancellationToken.ThrowIfCancellationRequested();

        options ??= new ObdClientOptions();
        ProtectedLogger logger = new(options.Logger);
        string name = connection.Name;

        ObdLog.Connecting(logger, name);
        ObdClient? client = null;
        long start = Stopwatch.GetTimestamp();
        try
        {
            client = new ObdClient(isAsync ? await connection.OpenAsync(cancellationToken).ConfigureAwait(false) : connection.Open(), name, options, logger);
            await client.InitializeAsync(isAsync, cancellationToken).ConfigureAwait(false);
            options.Metrics.AddOperation(nameof(Connect), start);
            return client;
        }
        catch (Exception exception)
        {
            if (exception is not OperationCanceledException)
            {
                ObdLog.ConnectingFailed(logger, name, exception);
                options.Metrics.AddOperation(nameof(Connect), start, exception);
            }

            if (client != null)
                await client.DisposeAsync(isAsync).ConfigureAwait(false);

            throw;
        }
    }

    // Nobody else knows the client yet, so this doesn't have to wait for its turn.
    private async ValueTask InitializeAsync(bool isAsync, CancellationToken cancellationToken)
    {
        await SetUpAsync(isAsync, cancellationToken).ConfigureAwait(false);
        await ReadSupportedPidsAsync(Pids.MassAirFlowMaximum.Id, isAsync, cancellationToken).ConfigureAwait(false);

        SensorMaximums sensors = await ReadMaximumAsync(Pids.SensorMaximums, isAsync, cancellationToken).ConfigureAwait(false);
        MassFlow? massAirFlow = await ReadMaximumAsync(Pids.MassAirFlowMaximum, isAsync, cancellationToken).ConfigureAwait(false);
        _scale = new SensorScale(sensors, massAirFlow);
    }

    private async ValueTask<T?> ReadMaximumAsync<T>(Pid<T> pid, bool isAsync, CancellationToken cancellationToken)
    {
        if (!_pidSupport.Contains(pid.Id))
            return default;

        IReadOnlyList<EcuMessage> answers = await ReadIfAvailableAsync(pid, isAsync, cancellationToken).ConfigureAwait(false);
        return answers.Count > 0 ? Decode<T>(GetMainAnswer(answers), pid, pid, default, _logger).Value : default;
    }

    // Brings the adapter into a known state and connects it to the car. This is also needed after the adapter has restarted or lost the car.
    private async ValueTask SetUpAsync(bool isAsync, CancellationToken cancellationToken)
    {
        await ResetSettingsAsync(isAsync, cancellationToken).ConfigureAwait(false);

        // TP doesn't save the protocol permanently, unlike SP.
        await SendSettingAsync(Encoding.ASCII.GetBytes($"ATTP{(int)_options.Protocol:X}"), isAsync, cancellationToken).ConfigureAwait(false);

        // The adapter connects to the car with the first request. The answer can only be read once the protocol is known.
        Pid pid = Pids.SupportedPids01To20;
        ReadOnlyMemory<byte> answer = await SendAsync(pid.Request, _options.SearchTimeout, isAsync, cancellationToken).ConfigureAwait(false);

        // Errors look the same with every protocol.
        ObdResponse response = ResponseParser.ParseCan(answer);
        if (response.Error is not (ObdError.UnableToConnect or ObdError.NoData or ObdError.BusError or ObdError.Interrupted or ObdError.AdapterReset or ObdError.AdapterFailure))
        {
            Protocol = ParseProtocol(await SendAsync(ProtocolCommand, SettingTimeout, isAsync, cancellationToken).ConfigureAwait(false));
            response = Parse(answer);
        }

        IReadOnlyList<EcuMessage> answers = GetAnswers(response, pid);
        if ((_nextSupportedBlock == 0) && (response.Error == null))
            AddSupportedPids(answers);

        _needsSetup = false;
        ObdLog.CarConnected(_logger, Protocol);
    }

    // Turns on everything the parsers need. Nothing is sent to the car.
    private async ValueTask ResetSettingsAsync(bool isAsync, CancellationToken cancellationToken)
    {
        _needsSetup = true;
        _hasCustomSettings = false;
        _answerCounter.Clear();
        _target = null;

        await SendSettingAsync(DefaultsCommand, isAsync, cancellationToken).ConfigureAwait(false);
        foreach (byte[] command in OptionalCommands)
            await SendAsync(command, SettingTimeout, isAsync, cancellationToken).ConfigureAwait(false);

        // Without headers nobody knows which ECU has answered. This is also the first command that should have no echo.
        await SendSettingAsync(HeadersCommand, isAsync, cancellationToken).ConfigureAwait(false);
        _canDetectRestart = !_session.HasEchoed;
    }

    private async ValueTask SendSettingAsync(byte[] command, bool isAsync, CancellationToken cancellationToken)
    {
        ReadOnlyMemory<byte> answer = await SendAsync(command, SettingTimeout, isAsync, cancellationToken).ConfigureAwait(false);
        if (!IsOk(answer))
            throw CreateUnknownCommandException(Encoding.ASCII.GetString(command), answer);
    }

    private static bool IsOk(ReadOnlyMemory<byte> answer) => answer.Span.IndexOf("OK"u8) >= 0;

    private static ObdException CreateUnknownCommandException(string command, ReadOnlyMemory<byte> answer)
        => new(ObdError.UnknownCommand, $"The adapter does not support the command '{command}'.", Encoding.Latin1.GetString(answer.Span));

    private static ObdProtocol ParseProtocol(ReadOnlyMemory<byte> answer)
    {
        // An A in front of the number means that the adapter has found the protocol itself.
        ReadOnlySpan<byte> number = answer.Span.Trim("\r\n "u8);
        if (number is [(byte)'A', _])
            number = number[1..];

        if (number is [>= (byte)'1' and <= (byte)'9'])
            return (ObdProtocol)(number[0] - '0');

        throw new ObdException(ObdError.UnexpectedResponse, "The car uses a protocol that is not supported.", Encoding.Latin1.GetString(answer.Span));
    }

    #endregion

    #region Methods - Supported PIDs

    /// <summary>
    /// Returns the PIDs the car supports and blocks until it has answered. The car is only asked once.
    /// </summary>
    /// <remarks>
    /// PIDs that are not part of <see cref="ObdClientOptions.Pids"/> are included too, and return their bytes as <see cref="IReadOnlyList{T}"/>.
    /// The PIDs that only tell which other PIDs are supported are left out.
    /// </remarks>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The PIDs that are supported by at least one ECU, sorted by their number.</returns>
    /// <exception cref="ObdException">There is no usable answer.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public IReadOnlyList<Pid> GetSupportedPids(CancellationToken cancellationToken = default) => GetResult(GetSupportedPidsAsync(false, cancellationToken));

    /// <summary>
    /// Returns the PIDs the car supports without blocking. The car is only asked once.
    /// </summary>
    /// <inheritdoc cref="GetSupportedPids"/>
    public Task<IReadOnlyList<Pid>> GetSupportedPidsAsync(CancellationToken cancellationToken = default) => GetSupportedPidsAsync(true, cancellationToken).AsTask();

    private async ValueTask<IReadOnlyList<Pid>> GetSupportedPidsAsync(bool isAsync, CancellationToken cancellationToken)
    {
        long start = Stopwatch.GetTimestamp();
        await EnterAsync(isAsync, cancellationToken).ConfigureAwait(false);
        try
        {
            _supportedPids ??= await MeasureAsync(nameof(GetSupportedPids), start, ReadAllSupportedPidsAsync(isAsync, cancellationToken)).ConfigureAwait(false);
            return Array.AsReadOnly(_supportedPids);
        }
        finally
        {
            _turn.Exit();
        }
    }

    private async ValueTask<Pid[]> ReadAllSupportedPidsAsync(bool isAsync, CancellationToken cancellationToken)
    {
        await ReadSupportedPidsAsync(PidCount - 1, isAsync, cancellationToken).ConfigureAwait(false);
        return GetPids(Enumerable.Range(0, PidCount).Where(id => _pidSupport.Contains(id) && (id % PidsPerBlock != 0)).Select(id => (byte)id));
    }

    // Reads the lists up to the one that contains the given PID.
    private async ValueTask ReadSupportedPidsAsync(int lastId, bool isAsync, CancellationToken cancellationToken)
    {
        // Each list tells if there is another one.
        while ((_nextSupportedBlock < lastId) && ((_nextSupportedBlock == 0) || _pidSupport.Contains(_nextSupportedBlock)))
            AddSupportedPids(await ReadIfAvailableAsync(GetSupportedPidsBlock(_nextSupportedBlock), isAsync, cancellationToken).ConfigureAwait(false));
    }

    private void AddSupportedPids(IReadOnlyList<EcuMessage> answers)
    {
        Pid<IReadOnlyList<byte>> block = GetSupportedPidsBlock(_nextSupportedBlock);
        foreach (EcuMessage answer in answers)
        {
            PidSupport ecu = GetPidSupport(answer.Ecu);
            foreach (byte id in Decode<IReadOnlyList<byte>>(answer, block, block, default, _logger).Value)
            {
                _pidSupport.Add(id);
                ecu.Add(id);
            }
        }

        _nextSupportedBlock += PidsPerBlock;
    }

    // Creates an empty list for ECUs that have not answered.
    private PidSupport GetPidSupport(uint ecu)
    {
        if (!_ecuPidSupport.TryGetValue(ecu, out PidSupport? result))
            _ecuPidSupport[ecu] = result = new PidSupport();

        return result;
    }

    private Pid[] GetPids(IEnumerable<byte> ids)
    {
        Dictionary<byte, Pid> known = [];
        foreach (Pid pid in _options.Pids)
            known[pid.Id] = pid;

        return [.. ids.Order().Select(id => known.GetValueOrDefault(id) ?? CreateUnknownPid(id))];
    }

    private static Pid<IReadOnlyList<byte>> CreateUnknownPid(byte id) => new(id, $"PID {id:X2}", null, d => d.Bytes.ToArray());

    private static Pid<IReadOnlyList<byte>> GetSupportedPidsBlock(int id) => id switch
    {
        0x00 => Pids.SupportedPids01To20,
        0x20 => Pids.SupportedPids21To40,
        0x40 => Pids.SupportedPids41To60,
        0x60 => Pids.SupportedPids61To80,
        0x80 => Pids.SupportedPids81ToA0,
        0xA0 => Pids.SupportedPidsA1ToC0,
        0xC0 => Pids.SupportedPidsC1ToE0,
        _ => Pids.SupportedPidsE1ToFF
    };

    // For data the car has announced. Tries twice, because a wrong result would be remembered until the client is disposed.
    private async ValueTask<IReadOnlyList<EcuMessage>> ReadIfAvailableAsync(Pid pid, bool isAsync, CancellationToken cancellationToken)
    {
        ObdResponse response = await ExecuteAsync(pid, isAsync, cancellationToken).ConfigureAwait(false);
        if (response.Error != null)
            response = await ExecuteAsync(pid, isAsync, cancellationToken).ConfigureAwait(false);

        try
        {
            return GetAnswers(response, pid);
        }
        catch (ObdException exception) when (IsNotAvailable(exception))
        {
            return [];
        }
    }

    #endregion

    #region Methods - Requests

    // The methods with the parameter isAsync contain the logic for synchronous and asynchronous callers. If it is false, they block instead of waiting
    // and are always completed when they return.

    // The start has to be taken before the task is created. Without a listener this returns the task itself.
    private ValueTask<T> MeasureAsync<T>(string operation, long start, ValueTask<T> task) => _options.Metrics.IsEnabled ? AddOperationAsync(operation, start, task) : task;

    private async ValueTask<T> AddOperationAsync<T>(string operation, long start, ValueTask<T> task)
    {
        try
        {
            T result = await task.ConfigureAwait(false);
            _options.Metrics.AddOperation(operation, start);
            return result;
        }
        catch (ObdException exception)
        {
            // Everything else is a wrong argument, or the app doesn't want the result anymore.
            _options.Metrics.AddOperation(operation, start, exception);
            throw;
        }
    }

    private async ValueTask<IReadOnlyList<EcuMessage>> RequestAsync(ObdCommand command, bool isAsync, CancellationToken cancellationToken, bool hasToBeComplete = false)
    {
        ArgumentNullException.ThrowIfNull(command);
        CheckService(command);

        await EnterAsync(isAsync, cancellationToken).ConfigureAwait(false);
        try
        {
            ObdResponse response = command.OnlyReads ? await ExecuteAsync(command, isAsync, cancellationToken).ConfigureAwait(false)
                                                     : await ExecuteUnrestrictedAsync(command, isAsync, cancellationToken).ConfigureAwait(false);
            return GetAnswers(response, command, hasToBeComplete);
        }
        finally
        {
            _turn.Exit();
        }
    }

    // Everything that could change something in the car is refused before it reaches the adapter.
    private void CheckService(ObdCommand command)
    {
        if (!command.OnlyReads && !_options.AllowUnrestrictedCommands)
            throw new InvalidOperationException($"The command '{command.Name}' with the service {command.Service:X2} is not allowed, because it is not known to only read data. "
                                              + $"Set {nameof(ObdClientOptions)}.{nameof(ObdClientOptions.AllowUnrestrictedCommands)} to turn on all services.");
    }

    private async ValueTask<ObdResponse> ExecuteUnrestrictedAsync(ObdCommand command, bool isAsync, CancellationToken cancellationToken)
    {
        // After a restart the adapter would send the request to all ECUs instead of the selected one. If this is the case, it is set up again first.
        if (!_needsSetup)
            await HasRestartedAsync(isAsync, cancellationToken).ConfigureAwait(false);

        return await ExecuteAsync(command.Request, isAsync, cancellationToken, command.Target, false).ConfigureAwait(false);
    }

    // Has to be called by the one whose turn it is.
    private async ValueTask<ObdResponse> ExecuteAsync(ObdCommand command, bool isAsync, CancellationToken cancellationToken)
    {
        // Other services can have a different number of answers each time. Old cars with J1850 may not be able to handle requests that follow each other too fast.
        bool isPredictable = (command.Service == Pid.LiveDataService) || ((command.Service is ManufacturerDataService or ObdCommand.LocalDataService) && (command.Target != null));
        if (!_canLimitAnswers || !isPredictable || (command.Parameters.Length > CombinedRequest.MaximumCount) || (Protocol is ObdProtocol.J1850Pwm or ObdProtocol.J1850Vpw))
            return await ExecuteAsync(command.Request, isAsync, cancellationToken, command.Target).ConfigureAwait(false);

        if (_answerCounter.GetExpectedLineCount(command) is int lineCount)
        {
            ObdResponse limited = await ExecuteAsync([.. command.Request, (byte)"0123456789ABCDEF"[lineCount]], isAsync, cancellationToken, command.Target).ConfigureAwait(false);
            if (_answerCounter.Check(command, limited) || (limited.Error is not (null or ObdError.DataError or ObdError.UnexpectedResponse or ObdError.UnknownCommand)))
                return limited;

            // Adapters before version 1.3 don't know this.
            if (limited.Error == ObdError.UnknownCommand)
                _canLimitAnswers = false;

            ObdLog.AnswerCountChanged(_logger, command.Name);

            // The prompt could belong to something else, so the real answer could still arrive.
            _session.RequireSynchronization();
        }

        ObdResponse response = await ExecuteAsync(command.Request, isAsync, cancellationToken, command.Target).ConfigureAwait(false);
        _answerCounter.Learn(command, response);
        return response;
    }

    // Requests that change something must not be repeated, because nobody knows if the car has already received them.
    private async ValueTask<ObdResponse> ExecuteAsync(byte[] request, bool isAsync, CancellationToken cancellationToken, EcuAddress? target = null, bool canRepeat = true)
    {
        for (int i = 0; i < 2; i++)
        {
            // Ends queries that have waited for their turn or need several requests.
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            if (_needsSetup)
                await SetUpAsync(isAsync, cancellationToken).ConfigureAwait(false);

            if (await TrySelectEcuAsync(target, isAsync, cancellationToken).ConfigureAwait(false)
             && (await TrySendAsync(request, isAsync, cancellationToken).ConfigureAwait(false) is ObdResponse response))
            {
                CheckIfCarIsLost(response.Error);

                // Others should not have received the request.
                return target == null ? response : response.KeepOnly(target.ResponseId);
            }

            ReportRestart();

            // The answer could have been the startup banner. In this case the one of the request is still missing.
            _session.RequireSynchronization();

            if (!canRepeat)
                throw new ObdException(ObdError.AdapterReset, "The adapter has restarted during the request. The car could have received it anyway.");
        }

        throw CreateRestartException();
    }

    // Without a connection to the car the adapter may search again, which takes longer than a normal request.
    private void CheckIfCarIsLost(ObdError? error)
    {
        _needsSetup = error == ObdError.UnableToConnect;
        if (!_needsSetup)
            return;

        ObdLog.CarLost(_logger);
        _options.Metrics.AddRecovery(RecoveryReason.CarLost);
    }

    // Asks the adapter for something harmless, because a restart is only noticed with the next command.
    private async ValueTask<bool> HasRestartedAsync(bool isAsync, CancellationToken cancellationToken)
    {
        ReadOnlyMemory<byte> answer = await SendAsync(ProtocolCommand, SettingTimeout, isAsync, cancellationToken).ConfigureAwait(false);
        if (!IsRestarted(Parse(answer)))
            return false;

        ReportRestart();
        _session.RequireSynchronization();
        return true;
    }

    private void ReportRestart()
    {
        _needsSetup = true;
        ObdLog.AdapterRestarted(_logger);
        _options.Metrics.AddRecovery(RecoveryReason.AdapterRestarted);
    }

    private static ObdException CreateRestartException() => new(ObdError.AdapterReset, "The adapter keeps restarting. Check its power supply.");

    // Returns null if the adapter has restarted.
    private async ValueTask<ObdResponse?> TrySendAsync(byte[] request, bool isAsync, CancellationToken cancellationToken)
    {
        ObdResponse response = Parse(await SendAsync(request, _options.RequestTimeout, isAsync, cancellationToken).ConfigureAwait(false));
        return IsRestarted(response) ? null : response;
    }

    // After a restart the adapter uses its default settings, so even an answer that looks fine can't be trusted.
    private bool IsRestarted(ObdResponse response) => (response.Error == ObdError.AdapterReset) || (_canDetectRestart && _session.HasEchoed);

    private IReadOnlyList<EcuMessage> GetAnswers(ObdResponse response, ObdCommand command, bool hasToBeComplete = false)
    {
        try
        {
            return hasToBeComplete ? response.GetCompleteAnswers(command.Service, command.RepeatedParameters) : response.GetAnswers(command.Service, command.RepeatedParameters);
        }
        catch (ObdException exception)
        {
            ObdLog.RequestFailed(_logger, command.Name, exception.Error);

            // Could be something else the adapter has sent. Without this, every following request would get the answer of the one before.
            if (exception.Error is ObdError.UnexpectedResponse or ObdError.AdapterReset)
                _session.RequireSynchronization();

            throw;
        }
    }

    private async ValueTask<ReadOnlyMemory<byte>> SendAsync(byte[] command, TimeSpan timeout, bool isAsync, CancellationToken cancellationToken)
    {
        _isResponding = false;
        try
        {
            ReadOnlyMemory<byte> answer = isAsync ? await _session.SendAsync(command, timeout, cancellationToken).ConfigureAwait(false)
                                                  : _session.Send(command, timeout, cancellationToken);
            _isResponding = true;
            return answer;
        }
        catch (OperationCanceledException)
        {
            // It was the app that has stopped waiting, so there is no reason to think that something is wrong with the adapter.
            _isResponding = true;
            throw;
        }
    }

    private async ValueTask EnterAsync(bool isAsync, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        await EnterWhileListeningAsync(isAsync, cancellationToken).ConfigureAwait(false);
        if (!_isListening)
            return;

        _turn.Exit();
        throw new ObdException(ObdError.AdapterBusy, "The adapter listens to the CAN bus and can't do anything else until this has ended.");
    }

    // Only for the one who listens.
    private async ValueTask EnterWhileListeningAsync(bool isAsync, CancellationToken cancellationToken)
    {
        if (isAsync)
            await _turn.EnterAsync(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        else
            _turn.Enter(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    private ObdResponse Parse(ReadOnlyMemory<byte> answer) => Protocol switch
    {
        ObdProtocol.J1850Pwm or ObdProtocol.J1850Vpw => ResponseParser.ParseJ1850(answer),
        ObdProtocol.Iso9141 or ObdProtocol.KwpSlowInit or ObdProtocol.KwpFastInit => ResponseParser.ParseKLine(answer),
        _ => ResponseParser.ParseCan(answer)
    };

    internal static Reading<T> Decode<T>(EcuMessage answer, ObdCommand command, IObdDecoder<T> decoder, SensorScale scale, ILogger logger)
    {
        try
        {
            return new Reading<T>(decoder.Decode(answer.Data.Span, scale), answer.Ecu);
        }
        catch (Exception exception) when (exception is ArgumentException or IndexOutOfRangeException)
        {
            ObdLog.RequestFailed(logger, command.Name, ObdError.DataError);
            throw new ObdException(ObdError.DataError, $"The answer to '{command.Name}' is too short or contains an invalid value.", Convert.ToHexString(answer.Data.Span), exception);
        }
    }

    // The engine has the lowest address. The order of the answers can differ each time.
    private static EcuMessage GetMainAnswer(IReadOnlyList<EcuMessage> answers)
    {
        EcuMessage result = answers[0];
        for (int i = 1; i < answers.Count; i++)
            if (answers[i].Ecu < result.Ecu)
                result = answers[i];

        return result;
    }

    private static bool IsNotAvailable(ObdException exception) => exception.Error is ObdError.NoData or ObdError.Rejected;

    #endregion

    #region Methods - Addressing

    private void CheckTarget(EcuAddress? target)
    {
        if (target?.IsUsableWith(Protocol) == false)
            throw new ObdException(ObdError.NoData, $"The car can't have an ECU with the address {target}, because it uses the protocol {Protocol}.");
    }

    // Tells the adapter which ECU the next request is for. Nothing is sent if this hasn't changed. Returns false if the adapter has restarted.
    private async ValueTask<bool> TrySelectEcuAsync(EcuAddress? target, bool isAsync, CancellationToken cancellationToken)
    {
        if (_target == target)
            return true;

        CheckTarget(target);

        // If anything goes wrong or is cancelled, nobody knows which settings the adapter uses. A normal request would then reach the wrong ECU.
        _needsSetup = true;

        if ((_target?.NeedsFilter == true) && (target?.NeedsFilter != true))
            foreach (string command in EcuSelection.ResetCommands)
                if (!IsOk(await SendAsync(Encoding.ASCII.GetBytes(command), SettingTimeout, isAsync, cancellationToken).ConfigureAwait(false)))
                {
                    // Older adapters can only reset everything at once. It is also possible that this one has restarted.
                    _session.RequireSynchronization();
                    await SetUpAsync(isAsync, cancellationToken).ConfigureAwait(false);
                    break;
                }

        if (_target != target)
        {
            _needsSetup = true;
            foreach (string command in EcuSelection.GetCommands(Protocol, target))
            {
                ReadOnlyMemory<byte> answer = await SendAsync(Encoding.ASCII.GetBytes(command), SettingTimeout, isAsync, cancellationToken).ConfigureAwait(false);
                if (IsOk(answer))
                    continue;

                if (IsRestarted(Parse(answer)))
                    return false;

                // Could be something else the adapter has sent.
                _session.RequireSynchronization();
                throw CreateUnknownCommandException(command, answer);
            }

            _target = target;
        }

        _needsSetup = false;
        return true;
    }

    #endregion

    #region Methods - Closing

    /// <summary>
    /// Closes the connection. Queries that are still waiting fail with an <see cref="ObjectDisposedException"/>. Only the current request gets a second to end properly.
    /// </summary>
    public void Dispose() => GetResult(DisposeAsync(false));

    /// <summary>
    /// Closes the connection without blocking. Queries that are still waiting fail with an <see cref="ObjectDisposedException"/>. Only the current request gets a second to end properly.
    /// </summary>
    /// <returns>A task that ends when the connection is closed.</returns>
    public async ValueTask DisposeAsync() => await DisposeAsync(true).ConfigureAwait(false);

    private async ValueTask<bool> DisposeAsync(bool isAsync)
    {
        if (_isDisposed)
            return false;

        _isDisposed = true;

        // Otherwise the adapter would keep the connection to the car alive. If it doesn't respond, it isn't worth waiting for.
        if (isAsync ? await _turn.EnterAsync(CloseTimeout).ConfigureAwait(false) : _turn.Enter(CloseTimeout))
        {
            try
            {
                if (_isResponding)
                {
                    // The adapter could still be busy with a cancelled request.
                    using CancellationTokenSource timeout = new(CloseTimeout);
                    await SendAsync(CloseCommand, CloseTimeout, isAsync, timeout.Token).ConfigureAwait(false);
                }
            }
            catch (Exception exception) when (exception is ObdException or ObjectDisposedException or OperationCanceledException)
            {
                // The connection is closed either way.
            }
            finally
            {
                _turn.Exit();
            }
        }

        if (isAsync)
            await _session.DisposeAsync().ConfigureAwait(false);
        else
            _session.Dispose();

        ObdLog.Disconnected(_logger, _connectionName);
        return true;
    }

    [SuppressMessage("Reliability", "CA2012", Justification = "The task is already completed.")]
    private static T GetResult<T>(ValueTask<T> task)
    {
        Debug.Assert(task.IsCompleted);
        return task.GetAwaiter().GetResult();
    }

    #endregion
}