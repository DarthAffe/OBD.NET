using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.Logging;
using OBD.NET.Commands;
using OBD.NET.Protocol;

namespace OBD.NET;

/// <summary>
/// Contains the values of several PIDs that were read together with <see cref="ObdClient.QueryMany(IEnumerable{Pid}, CancellationToken)"/> or by monitoring them.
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

    /// <summary>
    /// Gets the problem that has kept all values from being read, or <c>null</c> if there was none. This only happens while monitoring, because <see cref="ObdClient.QueryMany(IEnumerable{Pid}, CancellationToken)"/> throws it.
    /// </summary>
    public ObdException? Exception { get; }

    internal bool HasValues => _answers.Count > 0;

    #endregion

    #region Constructors

    internal ObdReadings(IReadOnlyList<Pid> pids, IReadOnlyDictionary<byte, EcuMessage> answers, SensorScale scale, ILogger logger)
    {
        this.Pids = pids;
        this._answers = answers;
        this._scale = scale;
        this._logger = logger;
    }

    internal ObdReadings(IReadOnlyList<Pid> pids, ObdException exception, ILogger logger)
        : this(Array.AsReadOnly([.. pids]), new Dictionary<byte, EcuMessage>(), default, logger)
    {
        this.Exception = exception;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Returns the value of a PID.
    /// </summary>
    /// <param name="pid">One of the PIDs that were asked for.</param>
    /// <returns>The value. If several ECUs have answered, it is the one of the ECU with the lowest address, which is usually the engine.</returns>
    /// <exception cref="ObdException">The car has not sent a value, or it can't be read. If there is an <see cref="Exception"/>, this one has the same reason.</exception>
    /// <exception cref="ArgumentException">The PID was not asked for.</exception>
    public Reading<T> Get<T>(Pid<T> pid) => Get<T>(pid, pid);

    /// <inheritdoc cref="Get{T}(Pid{T})"/>
    public Reading<object?> Get(Pid pid) => Get<object?>(pid, pid);

    /// <summary>
    /// Returns the value of a PID the car may not support.
    /// </summary>
    /// <param name="pid">One of the PIDs that were asked for.</param>
    /// <param name="reading">The value, if there is one.</param>
    /// <returns><c>true</c> if there is a value, <c>false</c> if the car has not sent one or there is an <see cref="Exception"/>.</returns>
    /// <exception cref="ObdException">The value can't be read.</exception>
    /// <exception cref="ArgumentException">The PID was not asked for.</exception>
    public bool TryGet<T>(Pid<T> pid, out Reading<T> reading) => TryGet<T>(pid, pid, out reading);

    /// <inheritdoc cref="TryGet{T}(Pid{T}, out Reading{T})"/>
    public bool TryGet(Pid pid, out Reading<object?> reading) => TryGet<object?>(pid, pid, out reading);

    private Reading<T> Get<T>(Pid pid, IObdDecoder<T> decoder)
    {
        if (TryGet(pid, decoder, out Reading<T> reading))
            return reading;

        throw Exception == null ? new ObdException(ObdError.NoData, $"The car has not sent a value for '{pid.Name}'.")
                                : new ObdException(Exception.Error, Exception.Message, Exception.Response, Exception);
    }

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