using System;
using System.Text;

namespace OBD.NET.Commands;

/// <summary>
/// Represents a request that can be sent to the car. Use <see cref="ObdCommand{T}"/> to define own commands and <see cref="Pid{T}"/> to define own PIDs.
/// </summary>
public abstract class ObdCommand : IObdDecoder<object?>
{
    #region Properties & Fields

    /// <summary>
    /// Gets the service (also called mode) the command belongs to.
    /// </summary>
    public byte Service { get; }

    private readonly byte[] _parameters;
    /// <summary>
    /// Gets the bytes that are sent after the service.
    /// </summary>
    public ReadOnlySpan<byte> Parameters => _parameters;

    /// <summary>
    /// Gets the name of the command.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the number of data bytes in the response, or <c>null</c> if it is unknown or differs between responses.
    /// </summary>
    public int? Length { get; }

    /// <summary>
    /// Gets the text that is sent to the adapter.
    /// </summary>
    internal byte[] Request { get; }

    #endregion

    #region Constructors

    private protected ObdCommand(byte service, ReadOnlySpan<byte> parameters, string name, int? length)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (length.HasValue)
            ArgumentOutOfRangeException.ThrowIfNegative(length.Value, nameof(length));

        this.Service = service;
        this._parameters = parameters.ToArray();
        this.Name = name;
        this.Length = length;
        this.Request = Encoding.ASCII.GetBytes($"{service:X2}{Convert.ToHexString(parameters)}");
    }

    #endregion

    #region Methods

    private protected ObdData GetData(ReadOnlySpan<byte> data)
    {
        if (Length is not int length)
            return new ObdData(data);

        if (data.Length < length)
            throw new ArgumentException($"'{Name}' needs {length} data bytes, but there are only {data.Length}.", nameof(data));

        return new ObdData(data[..length]);
    }

    object? IObdDecoder<object?>.Decode(ReadOnlySpan<byte> data, SensorScale scale) => DecodeObject(data, scale);

    private protected abstract object? DecodeObject(ReadOnlySpan<byte> data, SensorScale scale);

    /// <summary>
    /// Returns the name of the command.
    /// </summary>
    /// <returns>The name.</returns>
    public override string ToString() => Name;

    #endregion
}

/// <summary>
/// Represents a request that can be sent to the car and knows how to read the response.
/// </summary>
/// <typeparam name="T">The type of the value in the response.</typeparam>
public sealed class ObdCommand<T> : ObdCommand, IObdDecoder<T>
{
    #region Properties & Fields

    private readonly Func<ObdData, T> _decode;

    #endregion

    #region Constructors

    /// <summary>
    /// Defines a command.
    /// </summary>
    /// <param name="service">The service (also called mode) the command belongs to.</param>
    /// <param name="parameters">The bytes that are sent after the service.</param>
    /// <param name="name">The name of the command.</param>
    /// <param name="length">The number of data bytes in the response, not counting the repeated service and parameters, or <c>null</c> if it is unknown or differs between responses.</param>
    /// <param name="decode">The function that reads the value from the data bytes.</param>
    public ObdCommand(byte service, ReadOnlySpan<byte> parameters, string name, int? length, Func<ObdData, T> decode)
        : base(service, parameters, name, length)
    {
        ArgumentNullException.ThrowIfNull(decode);

        this._decode = decode;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Reads the value from the data bytes of a response.
    /// </summary>
    /// <param name="data">The data bytes, without the repeated service and parameters.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">There are fewer bytes than <see cref="ObdCommand.Length"/>.</exception>
    public T Decode(ReadOnlySpan<byte> data) => _decode(GetData(data));

    T IObdDecoder<T>.Decode(ReadOnlySpan<byte> data, SensorScale scale) => Decode(data);

    private protected override object? DecodeObject(ReadOnlySpan<byte> data, SensorScale scale) => Decode(data);

    #endregion
}