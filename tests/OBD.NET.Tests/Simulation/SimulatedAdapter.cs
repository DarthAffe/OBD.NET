using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Connections;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// An ELM327 without hardware. It behaves as described in the datasheet and answers with the lines set by <see cref="Respond"/>.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "The stream belongs to the one who opened the connection.")]
internal sealed class SimulatedAdapter : ObdConnection
{
    #region Constants

    public const string Version = "ELM327 v2.2";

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

    public override string Name => "Simulator";

    /// <summary>
    /// Gets the ECUs that answer PIDs without a line set by <see cref="Respond"/>. They have to be added before connecting.
    /// </summary>
    public List<SimulatedEcu> Ecus { get; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the adapter understands the number of expected lines at the end of a request.
    /// </summary>
    public bool CanLimitAnswers { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the adapter can remove its receive filter without losing the other settings.
    /// </summary>
    public bool CanResetFilter { get; set; } = true;

    /// <summary>
    /// Gets or sets the answer to ATDPN.
    /// </summary>
    public string Protocol { get; set; } = "A6";

    /// <summary>
    /// Gets or sets a value indicating whether the echo can't be turned off.
    /// </summary>
    public bool AlwaysEchoes { get; set; }

    /// <summary>
    /// Gets or sets how many bytes a single read returns at most, to simulate answers that arrive in small pieces.
    /// </summary>
    public int MaximumReadLength { get; set; } = int.MaxValue;

    /// <summary>
    /// Gets or sets how long an asynchronous write takes. Without a delay it completes right away.
    /// </summary>
    public TimeSpan WriteDelay { get; set; }

    /// <summary>
    /// Gets or sets how long an asynchronous flush takes. Without a delay it completes right away.
    /// </summary>
    public TimeSpan FlushDelay { get; set; }

    /// <summary>
    /// Gets or sets a function that returns how long the adapter takes to answer the next command. Without it, answers are sent right away.
    /// </summary>
    public Func<TimeSpan>? AnswerDelay { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the adapter doesn't notice anything it receives, for example because it has no power or is just starting.
    /// </summary>
    public bool IsSilent { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether writes wait until the stream is disposed.
    /// </summary>
    public bool IsWriteBlocked { get; set; }

    /// <summary>
    /// Gets or sets the exception that is thrown by writes.
    /// </summary>
    public Exception? WriteError { get; set; }

    /// <summary>
    /// Gets or sets how long closing the stream takes. Until then the adapter is still in use, but reads and writes already fail.
    /// </summary>
    public TimeSpan DisposeDelay { get; set; }

    /// <summary>
    /// Gets or sets the exception that is thrown after closing the stream.
    /// </summary>
    public Exception? DisposeError { get; set; }

    /// <summary>
    /// Gets how many bytes were sent to the adapter, including those it didn't notice.
    /// </summary>
    public int ReceivedCount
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
    public bool IsOpen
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
    /// Sets the lines the adapter answers a command with. This also replaces the built-in answers.
    /// </summary>
    public void Respond(string command, params string[] lines)
    {
        lock (_lock)
            _answers[Normalize(command)] = lines;
    }

    /// <summary>
    /// Sets the lines a single ECU answers a command with.
    /// </summary>
    /// <param name="header">The header the request has to be sent with, as it is given to the adapter.</param>
    /// <param name="command">The command.</param>
    /// <param name="lines">The lines.</param>
    public void RespondTo(string header, string command, params string[] lines) => Respond($"{header}:{command}", lines);

    /// <summary>
    /// Sets the lines the adapter answers a command with, but only for the next time.
    /// </summary>
    public void RespondOnce(string command, params string[] lines)
    {
        lock (_lock)
            _singleAnswers[Normalize(command)] = lines;
    }

    /// <summary>
    /// Sets the lines the adapter sends the next time it listens to the bus. Afterwards it continues to listen, except if the last line is an error.
    /// Can be called several times. The first line that is not a message is sent without a filter, as well as everything after it.
    /// </summary>
    public void Monitor(params string[] lines)
    {
        lock (_lock)
            _busMessages.Enqueue(lines);
    }

    /// <summary>
    /// Behaves as if the power was gone for a moment. All settings are lost, so there are also no headers until they are turned on again.
    /// </summary>
    public void Restart(string? banner)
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
    public void Hold(string command)
    {
        lock (_lock)
            _heldCommands.Add(Normalize(command));
    }

    /// <summary>
    /// Drops a command without an answer and a prompt, as if it had never arrived completely.
    /// </summary>
    public void Lose(string command)
    {
        lock (_lock)
            _lostCommands.Add(Normalize(command));
    }

    /// <summary>
    /// Sends text without waiting for a command. Nothing is added to it.
    /// </summary>
    public void Send(string text)
    {
        lock (_lock)
        {
            if (text.Contains('>'))
                _isBusy = false;

            _stream?.Deliver(Encoding.ASCII.GetBytes(text));
        }
    }

    /// <summary>
    /// Ends the connection. A waiting read returns 0, or throws the <paramref name="error"/> if there is one.
    /// </summary>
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
    public void Unplug(Exception? error = null)
    {
        lock (_lock)
            _stream?.Disconnect(error);
    }

    protected internal override Stream Open()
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

        StringBuilder output = new();
        foreach (string line in GetAnswer(command).Take(limit))
            output.Append(line).Append(LineEnd);

        output.Append(LineEnd).Append('>');

        TimeSpan delay = AnswerDelay?.Invoke() ?? TimeSpan.Zero;
        if (delay == TimeSpan.Zero)
            Send(output.ToString());
        else
            _ = SendLaterAsync(output.ToString(), delay, _executionCount);
    }

    private void StartMonitoring()
    {
        if (!_busMessages.TryDequeue(out string[]? lines))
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

    private string[] GetAnswer(string command)
    {
        string[]? answer = command.StartsWith("AT", StringComparison.Ordinal) ? ExecuteSetting(command[2..]) : null;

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
            return ["NO DATA"];

        if (lines != null)
            return _areHeadersMissing ? [.. lines.Select(x => x.StartsWith("7E", StringComparison.Ordinal) ? x[7..] : x)] : lines;

        if (answer != null)
            return answer;

        if ((command.Length == 0) || (command.Length % 2 == 1) || !command.All(char.IsAsciiHexDigit))
            return ["?"];

        string[] answers = command.StartsWith("01", StringComparison.Ordinal) ? [.. Ecus.Where(x => x.IsAddressedBy(_header)).SelectMany(x => x.Answer(Convert.FromHexString(command)[1..]))] : [];
        return answers.Length > 0 ? answers : ["NO DATA"];
    }

    // Drops what a real adapter would not notice: messages with other IDs, and the rest of long answers if the ECU was not told to continue.
    private string[] Receive(string[] lines)
    {
        List<string> result = [];
        foreach (string line in lines)
        {
            string text = Normalize(line);
            bool isStandardFrame = (text.Length > 3) && (text.Length % 2 == 1) && text.All(char.IsAsciiHexDigit);
            if (isStandardFrame)
            {
                string id = text[..3];
                bool isObd = id.StartsWith("7E", StringComparison.Ordinal);
                if (_filter == null ? !isObd : _filter != id)
                    continue;

                bool canContinue = _hasFlowControl ? (_flowControlHeader == _header) && (_flowControlData == "300000") : isObd;
                if ((text[3] == '2') && !canContinue)
                    continue;
            }

            result.Add(line);
        }

        return result.Count > 0 ? [.. result] : ["NO DATA"];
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

            // Only used if the test has set an answer.
            case "MA":
                return ["?"];

            case "RV":
                return ["12.6V"];

            case "IGN":
                return ["ON"];

            case "E0" or "E1":
                _isEchoOn = AlwaysEchoes || (setting == "E1");
                return ["OK"];

            case "L0" or "L1":
                _isLinefeedOn = setting == "L1";
                return ["OK"];

            case "DPN":
                return [Protocol];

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