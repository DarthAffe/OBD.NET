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
    private readonly StringBuilder _input = new();

    private SimulatedStream? _stream;
    private bool _isEchoOn = true;
    private bool _isLinefeedOn;
    private bool _areHeadersMissing;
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
    /// Sets the lines the adapter answers a command with, but only for the next time.
    /// </summary>
    public void RespondOnce(string command, params string[] lines)
    {
        lock (_lock)
            _singleAnswers[Normalize(command)] = lines;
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

        if (_singleAnswers.Remove(command, out string[]? lines) || _answers.TryGetValue(command, out lines))
            return _areHeadersMissing ? [.. lines.Select(x => x.StartsWith("7E", StringComparison.Ordinal) ? x[7..] : x)] : lines;

        if (answer != null)
            return answer;

        if ((command.Length == 0) || (command.Length % 2 == 1) || !command.All(char.IsAsciiHexDigit))
            return ["?"];

        string[] answers = command.StartsWith("01", StringComparison.Ordinal) ? [.. Ecus.SelectMany(x => x.Answer(Convert.FromHexString(command)[1..]))] : [];
        return answers.Length > 0 ? answers : ["NO DATA"];
    }

    private string[]? ExecuteSetting(string setting)
    {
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

            case "H0" or "D0" or "D1" or "S0" or "S1" or "M0" or "M1" or "AL" or "PC" or "AT0" or "AT1" or "AT2":
                return ["OK"];

            default:
                // Protocol and timeout, for example SP6, TPA6 and ST32.
                return (setting.Length > 2) && (setting[..2] is "SP" or "TP" or "ST") && setting[2..].All(char.IsAsciiHexDigit) ? ["OK"] : null;
        }
    }

    private void Reset()
    {
        _isEchoOn = true;
        _isLinefeedOn = false;
    }

    private static string Normalize(string command) => string.Concat(command.Where(c => (c != ' ') && !char.IsControl(c))).ToUpperInvariant();

    #endregion
}