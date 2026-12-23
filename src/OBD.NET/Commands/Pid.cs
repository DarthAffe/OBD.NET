using System;

namespace OBD.NET.Commands;

/// <summary>
/// Represents a live value of the car (service 01). Use <see cref="Pid{T}"/> to define own PIDs.
/// </summary>
public abstract class Pid : ObdCommand
{
    #region Constants

    internal const byte LiveDataService = 0x01;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the number of the PID.
    /// </summary>
    public byte Id { get; }

    #endregion

    #region Constructors

    private protected Pid(byte id, string name, int? length)
        : base(LiveDataService, [id], name, length)
    {
        this.Id = id;
    }

    #endregion
}

/// <summary>
/// Represents a live value of the car (service 01) and knows how to read it from the response.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <example>
/// <code>
/// public static readonly Pid&lt;Pressure&gt; Sensor = new(0xE1, "My sensor", 2, d => Pressure.FromKilopascals(d.UInt16(0) / 10.0));
/// </code>
/// </example>
public sealed class Pid<T> : Pid, IObdDecoder<T>
{
    #region Properties & Fields

    private readonly Func<ObdData, SensorScale, T> _decode;

    /// <summary>
    /// Gets the lowest and highest value the PID can report, or <c>null</c> if they are not defined. This is not the range that is normal for the car.
    /// Some cars can report higher values of the wide-range oxygen sensors, the intake manifold pressure and the mass air flow, see <see cref="Pids.SensorMaximums"/> and <see cref="Pids.MassAirFlowMaximum"/>.
    /// </summary>
    public ValueRange<T>? Range { get; init; }

    #endregion

    #region Constructors

    /// <summary>
    /// Defines a PID.
    /// </summary>
    /// <param name="id">The number of the PID.</param>
    /// <param name="name">The name of the PID.</param>
    /// <param name="length">The number of data bytes in the response, or <c>null</c> if it is unknown or differs between responses.</param>
    /// <param name="decode">The function that reads the value from the data bytes.</param>
    public Pid(byte id, string name, int? length, Func<ObdData, T> decode)
        : base(id, name, length)
    {
        ArgumentNullException.ThrowIfNull(decode);

        this._decode = (data, _) => decode(data);
    }

    /// <summary>
    /// Defines a PID with a scale that depends on the car.
    /// </summary>
    internal Pid(byte id, string name, int? length, Func<ObdData, SensorScale, T> decode)
        : base(id, name, length)
    {
        this._decode = decode;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the value from the data bytes of a response. This always uses the scale defined by the standard, while <see cref="ObdClient"/> uses the one of the car.
    /// </summary>
    /// <param name="data">The data bytes, without the repeated service and PID.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">There are fewer bytes than <see cref="ObdCommand.Length"/>.</exception>
    public T Decode(ReadOnlySpan<byte> data) => _decode(GetData(data), default);

    T IObdDecoder<T>.Decode(ReadOnlySpan<byte> data, SensorScale scale) => _decode(GetData(data), scale);

    private protected override object? DecodeObject(ReadOnlySpan<byte> data, SensorScale scale) => _decode(GetData(data), scale);

    #endregion
}