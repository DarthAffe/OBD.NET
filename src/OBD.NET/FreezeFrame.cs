using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using OBD.NET.Commands;
using OBD.NET.Protocol;
using OBD.NET.Values;

namespace OBD.NET;

/// <summary>
/// Contains the values an ECU has saved when it has detected a problem. They are read with <see cref="ObdClient.ReadFreezeFrames"/>.
/// </summary>
/// <example>
/// <code>
/// foreach (FreezeFrame frame in client.ReadFreezeFrames())
/// {
///     Console.WriteLine($"Saved because of {frame.TroubleCode}:");
///     if (frame.TryGet(Pids.EngineSpeed, out RotationalSpeed speed))
///         Console.WriteLine($"{speed.RevolutionsPerMinute} rpm");
/// }
/// </code>
/// </example>
public sealed class FreezeFrame
{
    #region Properties & Fields

    private readonly IReadOnlyDictionary<byte, EcuMessage> _answers;
    private readonly SensorScale _scale;
    private readonly ILogger _logger;

    /// <summary>
    /// Gets the ECU that has saved the values. For CAN this is the ID, for example 0x7E8 or 0x18DAF110. For older protocols it is the address, for example 0x10.
    /// </summary>
    public uint Ecu { get; }

    /// <summary>
    /// Gets the trouble code that was the reason to save the values.
    /// </summary>
    public TroubleCode TroubleCode { get; }

    /// <summary>
    /// Gets the PIDs that are part of the freeze frame according to the ECU, sorted by their number. If the ECU has not sent the value of one of them, <see cref="TryGet{T}(Pid{T}, out T)"/> returns <c>false</c>.
    /// </summary>
    public IReadOnlyList<Pid> Pids { get; }

    #endregion

    #region Constructors

    internal FreezeFrame(Reading<TroubleCode> troubleCode, IReadOnlyList<Pid> pids, IReadOnlyDictionary<byte, EcuMessage> answers, SensorScale scale, ILogger logger)
    {
        this.Ecu = troubleCode.Ecu;
        this.TroubleCode = troubleCode.Value;
        this.Pids = pids;
        this._answers = answers;
        this._scale = scale;
        this._logger = logger;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Returns the saved value of a PID.
    /// </summary>
    /// <param name="pid">The PID.</param>
    /// <returns>The value at the time the problem was detected.</returns>
    /// <exception cref="ObdException">The freeze frame doesn't contain the value, or it can't be read.</exception>
    public T Get<T>(Pid<T> pid) => Get<T>(pid, pid);

    /// <inheritdoc cref="Get{T}(Pid{T})"/>
    public object? Get(Pid pid) => Get<object?>(pid, pid);

    /// <summary>
    /// Returns the saved value of a PID that may not be part of the freeze frame.
    /// </summary>
    /// <param name="pid">The PID.</param>
    /// <param name="value">The value at the time the problem was detected, if there is one.</param>
    /// <returns><c>true</c> if there is a value, otherwise <c>false</c>.</returns>
    /// <exception cref="ObdException">The value can't be read.</exception>
    public bool TryGet<T>(Pid<T> pid, [MaybeNullWhen(false)] out T value) => TryGet<T>(pid, pid, out value);

    /// <inheritdoc cref="TryGet{T}(Pid{T}, out T)"/>
    public bool TryGet(Pid pid, out object? value) => TryGet<object?>(pid, pid, out value);

    private T Get<T>(Pid pid, IObdDecoder<T> decoder)
        => TryGet(pid, decoder, out T? value) ? value : throw new ObdException(ObdError.NoData, $"The freeze frame of the ECU {Ecu:X} contains no value for '{pid.Name}'.");

    private bool TryGet<T>(Pid pid, IObdDecoder<T> decoder, [MaybeNullWhen(false)] out T value)
    {
        ArgumentNullException.ThrowIfNull(pid);

        if (!_answers.TryGetValue(pid.Id, out EcuMessage answer))
        {
            value = default;
            return false;
        }

        value = ObdClient.Decode(answer, pid, decoder, _scale, _logger).Value;
        return true;
    }

    #endregion
}