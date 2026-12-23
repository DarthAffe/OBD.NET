using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using OBD.NET.Commands;
using OBD.NET.Protocol;

namespace OBD.NET;

/// <summary>
/// Contains the values of several PIDs that were read together with <see cref="ObdClient.QueryMany"/>.
/// </summary>
/// <example>
/// <code>
/// ObdReadings readings = client.QueryMany([Pids.EngineSpeed, Pids.EngineOilTemperature]);
///
/// RotationalSpeed speed = readings.Get(Pids.EngineSpeed).Value;
/// if (readings.TryGet(Pids.EngineOilTemperature, out Reading&lt;Temperature&gt; oil))
///     Console.WriteLine(oil.Value.Celsius);
/// </code>
/// </example>
public sealed class ObdReadings
{
    #region Properties & Fields

    private readonly IReadOnlyDictionary<byte, EcuMessage> _answers;
    private readonly SensorScale _scale;
    private readonly ILogger _logger;

    /// <summary>
    /// Gets the PIDs that were asked for, including the ones without a value.
    /// </summary>
    public IReadOnlyList<Pid> Pids { get; }

    #endregion

    #region Constructors

    internal ObdReadings(IReadOnlyList<Pid> pids, IReadOnlyDictionary<byte, EcuMessage> answers, SensorScale scale, ILogger logger)
    {
        this.Pids = pids;
        this._answers = answers;
        this._scale = scale;
        this._logger = logger;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Returns the value of a PID.
    /// </summary>
    /// <param name="pid">One of the PIDs that were asked for.</param>
    /// <returns>The value. If several ECUs have answered, it is the one of the ECU with the lowest address, which is usually the engine.</returns>
    /// <exception cref="ObdException">The car has not sent a value, or it can't be read.</exception>
    /// <exception cref="ArgumentException">The PID was not asked for.</exception>
    public Reading<T> Get<T>(Pid<T> pid) => Get<T>(pid, pid);

    /// <inheritdoc cref="Get{T}(Pid{T})"/>
    public Reading<object?> Get(Pid pid) => Get<object?>(pid, pid);

    /// <summary>
    /// Returns the value of a PID the car may not support.
    /// </summary>
    /// <param name="pid">One of the PIDs that were asked for.</param>
    /// <param name="reading">The value, if there is one.</param>
    /// <returns><c>true</c> if there is a value, <c>false</c> if the car has not sent one.</returns>
    /// <exception cref="ObdException">The value can't be read.</exception>
    /// <exception cref="ArgumentException">The PID was not asked for.</exception>
    public bool TryGet<T>(Pid<T> pid, out Reading<T> reading) => TryGet<T>(pid, pid, out reading);

    /// <inheritdoc cref="TryGet{T}(Pid{T}, out Reading{T})"/>
    public bool TryGet(Pid pid, out Reading<object?> reading) => TryGet<object?>(pid, pid, out reading);

    private Reading<T> Get<T>(Pid pid, IObdDecoder<T> decoder)
        => TryGet(pid, decoder, out Reading<T> reading) ? reading : throw new ObdException(ObdError.NoData, $"The car has not sent a value for '{pid.Name}'.");

    private bool TryGet<T>(Pid pid, IObdDecoder<T> decoder, out Reading<T> reading)
    {
        ArgumentNullException.ThrowIfNull(pid);

        if (_answers.TryGetValue(pid.Id, out EcuMessage answer))
        {
            reading = ObdClient.Decode(answer, pid, decoder, _scale, _logger);
            return true;
        }

        if (!Pids.Any(x => x.Id == pid.Id))
            throw new ArgumentException($"'{pid.Name}' was not asked for.", nameof(pid));

        reading = default;
        return false;
    }

    #endregion
}