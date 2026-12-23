using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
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
    private readonly HashSet<string> _ignoredCommands = [];
    private readonly List<string> _commands = [];
    private readonly StringBuilder _input = new();

    private SimulatedStream? _stream;
    private bool _isEchoOn = true;
    private bool _isLinefeedOn;

    public override string Name => "Simulator";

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
    /// Leaves a command without an answer and a prompt. Use <see cref="Send"/> to answer it later.
    /// </summary>
    public void Ignore(string command)
    {
        lock (_lock)
            _ignoredCommands.Add(Normalize(command));
    }

    /// <summary>
    /// Sends text without waiting for a command. Nothing is added to it.
    /// </summary>
    public void Send(string text)
    {
        lock (_lock)
            _stream?.Deliver(Encoding.ASCII.GetBytes(text));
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
            foreach (byte value in data)
            {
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
        if (_ignoredCommands.Contains(command))
            return;

        StringBuilder output = new();
        foreach (string line in GetAnswer(command))
            output.Append(line).Append(LineEnd);

        Send(output.Append(LineEnd).Append('>').ToString());
    }

    private string[] GetAnswer(string command)
    {
        string[]? answer = command.StartsWith("AT", StringComparison.Ordinal) ? ExecuteSetting(command[2..]) : null;

        if (_answers.TryGetValue(command, out string[]? lines))
            return lines;

        if (answer != null)
            return answer;

        return (command.Length > 0) && command.All(char.IsAsciiHexDigit) ? ["NO DATA"] : ["?"];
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
                _isEchoOn = setting == "E1";
                return ["OK"];

            case "L0" or "L1":
                _isLinefeedOn = setting == "L1";
                return ["OK"];

            case "H0" or "H1" or "S0" or "S1" or "M0" or "M1" or "AL" or "PC" or "AT0" or "AT1" or "AT2":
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