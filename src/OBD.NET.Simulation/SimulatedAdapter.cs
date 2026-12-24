using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Commands;
using OBD.NET.Connections;

namespace OBD.NET.Simulation;

/// <summary>
/// An ELM327 and a car without hardware, for tests and to try an app at the desk.
/// </summary>
/// <remarks>
/// The <see cref="Ecus"/> answer requests for PIDs and for data of the manufacturer. Everything else, such as trouble codes, has to be set with <see cref="Respond"/> or <see cref="RespondTo(EcuAddress, string, string[])"/>.
/// Only one client can be connected at a time, as with a real adapter. Use a <see cref="NetworkAdapter"/> if the client is in another program.
/// </remarks>
/// <example>
/// <code>
/// SimulatedAdapter adapter = new();
/// adapter.Ecus.Add(new SimulatedEcu(0x7E8) { Values = { [0x0C] = [0x1A, 0xF8], [0x0D] = [50] } });
///
/// using ObdClient client = ObdClient.Connect(adapter);
/// Console.WriteLine(client.Query(Pids.VehicleSpeed).Value); // 50 km/h
/// </code>
/// </example>
[SuppressMessage("Design", "CA1001", Justification = "The stream belongs to the one who opened the connection.")]
public sealed class SimulatedAdapter : ObdConnection
{
    #region Constants

    internal const string Version = "ELM327 v2.2";
    private const string NoData = "NO DATA";
    private const string UnableToConnect = "UNABLE TO CONNECT";

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly Dictionary<string, string[]> _answers = [];
    private readonly Dictionary<string, string[]> _singleAnswers = [];
    private readonly HashSet<string> _heldCommands = [];
    private readonly HashSet<string> _lostCommands = [];
    private readonly List<string> _commands = [];
    private readonly Queue<string[]> _busMessages = [];
    private readonly StringBuilder _input = new();

    private SimulatedStream? _stream;
    private bool _isEchoOn = true;
    private bool _isLinefeedOn;
    private bool _areHeadersMissing;
    private string? _header;
    private string? _filter;
    private string? _flowControlHeader;
    private string? _flowControlData;
    private bool _hasFlowControl;
    private uint? _canMask;
    private uint? _canFilter;
    private bool _isAutoFormatting = true;
    private bool _isFilterOutdated;
    private bool _areSpacesOff;
    private bool _isBusy;
    private int _executionCount;
    private int _receivedCount;

    /// <inheritdoc />
    public override string Name => "Simulator";

    /// <summary>
    /// Gets the ECUs of the car. They have to be added before connecting.
    /// </summary>
    public IList<SimulatedEcu> Ecus { get; } = [];

    /// <summary>
    /// Gets or sets how long the adapter takes for every command, including its own settings. A slow connection such as Bluetooth belongs to it, too. By default there is no delay.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The time for a request is the sum of three delays: this one, the <see cref="SimulatedEcu.AnswerDelay"/> of the slowest ECU, and <see cref="WaitingTime"/>.
    /// With realistic values you can see how fast your way of reading is. All of them can be changed at any time.
    /// </para>
    /// <para>
    /// The delays are at least as long as specified, but the timer of the system is not exact. On Windows they can be about 15 ms longer.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// adapter.CommandDelay = TimeSpan.FromMilliseconds(20);
    /// adapter.WaitingTime = TimeSpan.FromMilliseconds(100);
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public TimeSpan CommandDelay
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
            field = value;
        }
    }

    /// <summary>
    /// Gets or sets how long the adapter waits for more answers after the last one, or for the first one if nobody answers. By default it doesn't wait.
    /// </summary>
    /// <remarks>
    /// The adapter doesn't wait if the client has told it how many lines to expect, and all of them have arrived.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public TimeSpan WaitingTime
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
            field = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the ignition of the car is on. This is the default. It can be changed at any time, for example to see how an app handles a parked car.
    /// </summary>
    /// <remarks>
    /// While the ignition is off, every request fails with <see cref="ObdError.UnableToConnect"/>, including those with an answer from <see cref="Respond"/>. The adapter still has power, so its own commands work.
    /// With a real car this can look different. Some ECUs still answer for a while, and the adapter could also report <see cref="ObdError.NoData"/> or <see cref="ObdError.BusError"/>.
    /// </remarks>
    public bool IsIgnitionOn
    {
        get
        {
            lock (_lock)
                return field;
        }
        set
        {
            lock (_lock)
                field = value;
        }
    } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the adapter understands the number of expected lines at the end of a request.
    /// </summary>
    internal bool CanLimitAnswers { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the adapter can remove its receive filter without losing the other settings.
    /// </summary>
    internal bool CanResetFilter { get; set; } = true;

    /// <summary>
    /// Gets or sets the protocol of the car. It has to be set before connecting.
    /// </summary>
    /// <remarks>
    /// The default is <see cref="ObdProtocol.Can11Bit500K"/>. The <see cref="Ecus"/> only work with CAN, and their IDs need the right length for the protocol.
    /// With older protocols, all answers have to be set with <see cref="Respond"/>, including the checksum at the end of each line.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a protocol a car can use.</exception>
    public ObdProtocol Protocol
    {
        get => (ObdProtocol)(ProtocolNumber[^1] - '0');
        set
        {
            if (!Enum.IsDefined(value) || (value == ObdProtocol.Automatic))
                throw new ArgumentOutOfRangeException(nameof(value), value, "The car needs a certain protocol.");

            ProtocolNumber = $"A{(int)value}";
        }
    }

    /// <summary>
    /// Gets or sets the answer to ATDPN.
    /// </summary>
    internal string ProtocolNumber { get; set; } = "A6";

    /// <summary>
    /// Gets or sets a value indicating whether the echo can't be turned off.
    /// </summary>
    internal bool AlwaysEchoes { get; set; }

    /// <summary>
    /// Gets or sets how many bytes a single read returns at most, to simulate answers that arrive in small pieces.
    /// </summary>
    internal int MaximumReadLength { get; set; } = int.MaxValue;

    /// <summary>
    /// Gets or sets how long an asynchronous write takes. Without a delay it completes right away.
    /// </summary>
    internal TimeSpan WriteDelay { get; set; }

    /// <summary>
    /// Gets or sets how long an asynchronous flush takes. Without a delay it completes right away.
    /// </summary>
    internal TimeSpan FlushDelay { get; set; }

    /// <summary>
    /// Gets or sets a function that returns how long the adapter takes to answer the next command, in addition to the other delays.
    /// </summary>
    internal Func<TimeSpan>? AnswerDelay { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the adapter doesn't notice anything it receives, for example because it has no power or is just starting.
    /// </summary>
    internal bool IsSilent { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether writes wait until the stream is disposed.
    /// </summary>
    internal bool IsWriteBlocked { get; set; }

    /// <summary>
    /// Gets or sets the exception that is thrown by writes.
    /// </summary>
    internal Exception? WriteError { get; set; }

    /// <summary>
    /// Gets or sets how long closing the stream takes. Until then the adapter is still in use, but reads and writes already fail.
    /// </summary>
    internal TimeSpan DisposeDelay { get; set; }

    /// <summary>
    /// Gets or sets the exception that is thrown after closing the stream.
    /// </summary>
    internal Exception? DisposeError { get; set; }

    /// <summary>
    /// Gets how many bytes were sent to the adapter, including those it didn't notice.
    /// </summary>
    internal int ReceivedCount
    {
        get
        {
            lock (_lock)
                return _receivedCount;
        }
    }

    /// <summary>
    /// Gets a value indicating whether someone is connected to the adapter.
    /// </summary>
    internal bool IsOpen
    {
        get
        {
            lock (_lock)
                return _stream != null;
        }
    }

    /// <summary>
    /// Gets all commands the adapter has executed so far, in upper case and without spaces.
    /// </summary>
    public IReadOnlyList<string> Commands
    {
        get
        {
            lock (_lock)
                return [.. _commands];
        }
    }

    private string LineEnd => _isLinefeedOn ? "\r\n" : "\r";

    #endregion

    #region Methods

    /// <summary>
    /// Sets the lines the adapter answers a command with. This also replaces the answers of the <see cref="Ecus"/> and the adapter itself.
    /// </summary>
    /// <remarks>
    /// The lines have to look like the ones of a real adapter that shows the headers. With CAN, this is the ID of the ECU, the number of bytes and then the message.
    /// Requests that are only sent to a single ECU don't get this answer, use <see cref="RespondTo(EcuAddress, string, string[])"/> for them.
    /// </remarks>
    /// <example>
    /// <code>
    /// adapter.Respond("03", "7E8 04 43 01 03 01"); // the engine has the trouble code P0301
    /// </code>
    /// </example>
    /// <param name="command">The command, for example <c>03</c> or <c>ATRV</c>. Upper case and spaces don't matter.</param>
    /// <param name="lines">The lines. Without any, there is only the prompt.</param>
    public void Respond(string command, params string[] lines)
    {
        lock (_lock)
            _answers[Normalize(command)] = lines;
    }

    /// <summary>
    /// Sets the lines a single ECU answers a command with, if the command is only sent to this ECU.
    /// </summary>
    /// <example>
    /// <code>
    /// adapter.RespondTo(new EcuAddress(0x7E1), "22 1940", "7E9 04 62 19 40 5A");
    /// </code>
    /// </example>
    /// <param name="ecu">The address of the ECU.</param>
    /// <param name="command">The command. Upper case and spaces don't matter.</param>
    /// <param name="lines">The lines, as described for <see cref="Respond"/>.</param>
    public void RespondTo(EcuAddress ecu, string command, params string[] lines)
    {
        ArgumentNullException.ThrowIfNull(ecu);
        RespondTo(SimulatedEcu.GetHeader(ecu), command, lines);
    }

    /// <summary>
    /// Sets the lines a single ECU answers a command with.
    /// </summary>
    /// <param name="header">The header the request has to be sent with, as it is given to the adapter.</param>
    /// <param name="command">The command.</param>
    /// <param name="lines">The lines.</param>
    internal void RespondTo(string header, string command, params string[] lines) => Respond($"{header}:{command}", lines);

    /// <summary>
    /// Sets the lines the adapter answers a command with, but only for the next time.
    /// </summary>
    internal void RespondOnce(string command, params string[] lines)
    {
        lock (_lock)
            _singleAnswers[Normalize(command)] = lines;
    }

    /// <summary>
    /// Sets the lines the adapter sends the next time it listens to the bus. Afterwards it continues to listen, except if the last line is an error.
    /// Can be called several times. The first line that is not a message is sent without a filter, as well as everything after it.
    /// </summary>
    internal void Monitor(params string[] lines)
    {
        lock (_lock)
            _busMessages.Enqueue(lines);
    }

    /// <summary>
    /// Restarts the adapter as if its power was gone for a moment, for example because the engine was started. The connection stays open.
    /// </summary>
    /// <remarks>
    /// The adapter loses its settings and doesn't finish the current command. The client notices this and sets it up again.
    /// The answers set with <see cref="Respond"/>, the <see cref="Ecus"/> and the <see cref="Commands"/> are kept.
    /// </remarks>
    public void Restart() => Restart(Version);

    /// <summary>
    /// Restarts the adapter with another text than usual, or without any. There are also no headers until they are turned on again.
    /// </summary>
    internal void Restart(string? banner)
    {
        lock (_lock)
        {
            Reset();
            _areHeadersMissing = true;
            if (banner != null)
                Send($"\r\r{banner}\r\r>");
        }
    }

    /// <summary>
    /// Keeps the adapter busy with a command until it is interrupted or a prompt is sent with <see cref="Send"/>.
    /// </summary>
    internal void Hold(string command)
    {
        lock (_lock)
            _heldCommands.Add(Normalize(command));
    }

    /// <summary>
    /// Drops a command without an answer and a prompt, as if it had never arrived completely.
    /// </summary>
    internal void Lose(string command)
    {
        lock (_lock)
            _lostCommands.Add(Normalize(command));
    }

    /// <summary>
    /// Sends text without waiting for a command. Nothing is added to it.
    /// </summary>
    internal void Send(string text)
    {
        lock (_lock)
        {
            if (text.Contains('>'))
                _isBusy = false;

            _stream?.Deliver(Encoding.ASCII.GetBytes(text));
        }
    }

    /// <summary>
    /// Ends the connection, for example to see how an app handles this. It is possible to connect again afterwards.
    /// </summary>
    /// <param name="error">The exception the client gets, or <c>null</c> if the connection just ends.</param>
    public void Disconnect(Exception? error = null)
    {
        lock (_lock)
        {
            _stream?.Disconnect(error);
            _stream = null;
        }
    }

    /// <summary>
    /// Ends the connection like <see cref="Disconnect"/>, but as with a serial port the adapter stays in use until the stream is closed.
    /// </summary>
    internal void Unplug(Exception? error = null)
    {
        lock (_lock)
            _stream?.Disconnect(error);
    }

    /// <inheritdoc />
    protected override Stream Open() => Connect();

    /// <summary>
    /// Opens the connection. <see cref="Open"/> does the same, but only the client can use it.
    /// </summary>
    internal Stream Connect()
    {
        lock (_lock)
        {
            if (_stream != null)
                throw new IOException("The adapter is already in use.");

            return _stream = new SimulatedStream(this);
        }
    }

    internal void Receive(ReadOnlySpan<byte> data)
    {
        lock (_lock)
        {
            _receivedCount += data.Length;
            if (IsSilent)
                return;

            foreach (byte value in data)
            {
                // The character that interrupts a busy adapter is discarded.
                if (_isBusy)
                {
                    Send($"STOPPED{LineEnd}{LineEnd}>");
                    continue;
                }

                char character = (char)value;
                if (_isEchoOn)
                    Send(character == '\r' ? LineEnd : character.ToString());

                if (character == '\r')
                    Execute();
                else
                    _input.Append(character);
            }
        }
    }

    internal void Release(SimulatedStream stream)
    {
        lock (_lock)
            if (_stream == stream)
                _stream = null;
    }

    private void Execute()
    {
        string command = Normalize(_input.ToString());
        _input.Clear();

        // A single carriage return repeats the last command.
        if (command.Length == 0)
            command = _commands.LastOrDefault(string.Empty);

        _commands.Add(command);
        _executionCount++;

        // An additional digit tells how many lines to wait for.
        int limit = int.MaxValue;
        if ((command.Length % 2 == 1) && command.All(char.IsAsciiHexDigit) && CanLimitAnswers)
        {
            limit = Convert.ToInt32(command[^1..], 16);
            command = command[..^1];
        }

        if (_lostCommands.Contains(command))
            return;

        _isBusy = true;
        if (_heldCommands.Contains(command))
            return;

        if ((command == "ATMA") && !_answers.ContainsKey(command) && !_singleAnswers.ContainsKey(command))
        {
            StartMonitoring();
            return;
        }

        string[] lines = GetAnswer(command, limit, out TimeSpan ecuDelay);
        StringBuilder output = new();
        foreach (string line in lines)
            output.Append(line).Append(LineEnd);

        output.Append(LineEnd).Append('>');

        TimeSpan delay = CommandDelay + ecuDelay + (AnswerDelay?.Invoke() ?? TimeSpan.Zero);
        if (IsRequest(command) && ((lines.Length < limit) || (lines is [NoData or UnableToConnect])))
            delay += WaitingTime;

        if (delay == TimeSpan.Zero)
            Send(output.ToString());
        else
            _ = SendLaterAsync(output.ToString(), delay, _executionCount);
    }

    private void StartMonitoring()
    {
        if (!IsIgnitionOn || !_busMessages.TryDequeue(out string[]? lines))
            return;

        StringBuilder output = new();
        bool isMessage = true;
        foreach (string line in lines)
        {
            // The ID is everything in front of the first space, as with the real adapter if the spaces are on. Extended IDs are written without spaces here.
            string[] parts = line.Split(' ', 2);
            isMessage &= (parts[0].Length is 3 or 8) && parts[0].All(char.IsAsciiHexDigit);

            // Without an own filter some adapters only pass on the answers to OBD requests.
            uint id = isMessage ? Convert.ToUInt32(parts[0], 16) : 0;
            if (isMessage && (((id ^ (_canFilter ?? 0x7E8)) & (_canMask ?? 0x7F8)) != 0))
                continue;

            string text = isMessage && _areSpacesOff ? line.Replace(" ", "", StringComparison.Ordinal) : line;
            output.Append(isMessage && _isAutoFormatting ? $"{text} <DATA ERROR" : text).Append(LineEnd);
        }

        if (!isMessage)
            output.Append(LineEnd).Append('>');

        Send(output.ToString());
    }

    private async Task SendLaterAsync(string text, TimeSpan delay, int execution)
    {
        await Task.Delay(delay).ConfigureAwait(false);

        lock (_lock)
            if (_isBusy && (_executionCount == execution))
                Send(text);
    }

    private string[] GetAnswer(string command, int limit, out TimeSpan ecuDelay)
    {
        ecuDelay = TimeSpan.Zero;
        string[]? answer = command.StartsWith("AT", StringComparison.Ordinal) ? ExecuteSetting(command[2..]) : null;

        if (!IsIgnitionOn && IsRequest(command))
            return [UnableToConnect];

        // Without an own header the request reaches everyone.
        bool isRequest = answer == null;
        string key = isRequest && (_header != null) ? $"{_header}:{command}" : command;
        if (_singleAnswers.Remove(key, out string[]? lines) || _answers.TryGetValue(key, out lines))
        {
            if (isRequest)
                lines = Receive(lines);
        }

        // The settings for listening make requests impossible.
        if (isRequest && (!_isAutoFormatting || _isFilterOutdated || (_canMask != null)))
            return [NoData];

        if (lines != null)
            return [.. lines.Select(x => _areHeadersMissing && x.StartsWith("7E", StringComparison.Ordinal) ? x[7..] : x).Take(limit)];

        if (answer != null)
            return answer;

        if (!IsRequest(command))
            return ["?"];

        // The fastest ECU is the first one. Those that are not needed for the expected number of lines don't delay the answer.
        byte[] request = Convert.FromHexString(command);
        List<string> received = [];
        foreach ((SimulatedEcu ecu, TimeSpan delay) in Ecus.Where(x => x.IsAddressedBy(_header)).Select(x => (x, x.AnswerDelay)).OrderBy(x => x.AnswerDelay))
        {
            string[] answers = [.. ecu.Answer(request, _header == null).Where(IsReceived)];
            if ((answers.Length == 0) || (received.Count >= limit))
                continue;

            received.AddRange(answers);
            ecuDelay = delay;
        }

        return received.Count > 0 ? [.. received.Take(limit)] : [NoData];
    }

    private static bool IsRequest(string command) => (command.Length > 0) && (command.Length % 2 == 0) && command.All(char.IsAsciiHexDigit);

    private string[] Receive(string[] lines)
    {
        string[] received = [.. lines.Where(IsReceived)];
        return received.Length > 0 ? received : [NoData];
    }

    // A real adapter doesn't notice messages with other IDs, and there is no rest of a long answer if the ECU was not told to continue.
    private bool IsReceived(string line)
    {
        string text = Normalize(line);
        bool isStandardFrame = (text.Length > 3) && (text.Length % 2 == 1) && text.All(char.IsAsciiHexDigit);
        if (!isStandardFrame)
            return true;

        string id = text[..3];
        bool isObd = id.StartsWith("7E", StringComparison.Ordinal);
        if (_filter == null ? !isObd : _filter != id)
            return false;

        bool canContinue = _hasFlowControl ? (_flowControlHeader == _header) && (_flowControlData == "300000") : isObd;
        return (text[3] != '2') || canContinue;
    }

    private string[]? ExecuteSetting(string setting)
    {
        if (setting.All(char.IsAsciiLetterOrDigit) && (ExecuteAddressing(setting) is bool isKnown))
            return isKnown ? ["OK"] : ["?"];

        switch (setting)
        {
            case "Z" or "WS":
                Reset();
                return ["", "", Version];

            case "D":
                Reset();
                return ["OK"];

            case "I":
                return [Version];

            // Only used if there is an own answer.
            case "MA":
                return ["?"];

            case "RV":
                return ["12.6V"];

            case "IGN":
                return [IsIgnitionOn ? "ON" : "OFF"];

            case "E0" or "E1":
                _isEchoOn = AlwaysEchoes || (setting == "E1");
                return ["OK"];

            case "L0" or "L1":
                _isLinefeedOn = setting == "L1";
                return ["OK"];

            case "DPN":
                return [ProtocolNumber];

            case "H1":
                _areHeadersMissing = false;
                return ["OK"];

            case "S0" or "S1":
                _areSpacesOff = setting == "S0";
                return ["OK"];

            case "CAF0" or "CAF1":
                _isAutoFormatting = setting == "CAF1";
                return ["OK"];

            case "H0" or "D0" or "D1" or "CSM1" or "M0" or "M1" or "AL" or "PC" or "AT0" or "AT1" or "AT2":
                return ["OK"];

            default:
                // Protocol and timeout, for example SP6, TPA6 and ST32.
                if (setting.StartsWith("TP", StringComparison.Ordinal) && (_canMask == null))
                    _isFilterOutdated = false;

                return (setting.Length > 2) && (setting[..2] is "SP" or "TP" or "ST") && setting[2..].All(char.IsAsciiHexDigit) ? ["OK"] : null;
        }
    }

    // Returns null if the setting is something else.
    private bool? ExecuteAddressing(string setting)
    {
        if (setting.StartsWith("SH", StringComparison.Ordinal))
        {
            _header = setting[2..];
            if (_header is "7DF" or "DB33F1" or "616AF1" or "686AF1" or "C233F1")
                _header = null;

            return true;
        }

        if (setting.StartsWith("CRA", StringComparison.Ordinal))
        {
            _filter = setting.Length > 3 ? setting[3..] : CanResetFilter ? null : _filter;
            if (CanResetFilter && (_canMask != null))
            {
                // The default filter only comes back with the protocol.
                _canMask = null;
                _canFilter = null;
                _isFilterOutdated = true;
            }

            return CanResetFilter || (setting.Length > 3);
        }

        if ((setting.Length is 5 or 10) && (setting[..2] is "CM" or "CF") && setting[2..].All(char.IsAsciiHexDigit))
        {
            if (setting.StartsWith("CM", StringComparison.Ordinal))
                _canMask = Convert.ToUInt32(setting[2..], 16);
            else
                _canFilter = Convert.ToUInt32(setting[2..], 16);

            return true;
        }

        if (setting.StartsWith("FCSH", StringComparison.Ordinal))
            _flowControlHeader = setting[4..];
        else if (setting.StartsWith("FCSD", StringComparison.Ordinal))
            _flowControlData = setting[4..];
        else if (setting is "FCSM0" or "FCSM1")
        {
            // Both have to be defined first.
            if ((setting == "FCSM1") && ((_flowControlHeader == null) || (_flowControlData == null)))
                return false;

            _hasFlowControl = setting == "FCSM1";
        }
        else
            return null;

        return true;
    }

    private void Reset()
    {
        _header = null;
        _filter = null;
        _flowControlHeader = null;
        _flowControlData = null;
        _hasFlowControl = false;
        _canMask = null;
        _canFilter = null;
        _isAutoFormatting = true;
        _isFilterOutdated = false;
        _areSpacesOff = false;
        _isEchoOn = true;
        _isLinefeedOn = false;
    }

    private static string Normalize(string command) => string.Concat(command.Where(c => (c != ' ') && !char.IsControl(c))).ToUpperInvariant();

    #endregion
}