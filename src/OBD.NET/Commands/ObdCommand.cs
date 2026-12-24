using System;
using System.Text;

namespace OBD.NET.Commands;

/// <summary>
/// Represents a request that can be sent to the car. Use <see cref="ObdCommand{T}"/> to define own commands and <see cref="Pid{T}"/> to define own PIDs.
/// </summary>
public abstract class ObdCommand : IObdDecoder<object?>
{
    #region Constants

    /// <summary>
    /// The service some older cars use for the data of the manufacturer (KWP2000). It has the same purpose as the service 22, but only a single byte as number.
    /// </summary>
    internal const byte LocalDataService = 0x21;

    private const byte TroubleCodeInformationService = 0x19;

    #endregion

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
    /// Gets the ECU the command is meant for, or <c>null</c> if all ECUs that are responsible for emissions should answer.
    /// </summary>
    public EcuAddress? Target { get; }

    /// <summary>
    /// Gets a value indicating whether the command is known to only read data. All others have to be allowed with <see cref="ObdClientOptions.AllowUnrestrictedCommands"/>.
    /// </summary>
    /// <remarks>
    /// This depends on the service. The service 21 also needs exactly one parameter, because a second one can tell the ECU to repeat its answer until it is stopped.
    /// </remarks>
    public bool OnlyReads => Service is 0x01 or 0x02 or 0x03 or 0x05 or 0x06 or 0x07 or 0x09 or 0x0A or TroubleCodeInformationService or 0x22
                          || ((Service == LocalDataService) && (_parameters.Length == 1));

    /// <summary>
    /// Gets the text that is sent to the adapter.
    /// </summary>
    internal byte[] Request { get; }

    /// <summary>
    /// Gets the parameters an ECU repeats in its answer. For trouble codes (service 19) this is only the first one, which tells what is requested.
    /// Commands that do more than reading have too many different rules, so nothing is expected from them.
    /// </summary>
    internal ReadOnlySpan<byte> RepeatedParameters => !OnlyReads ? default : (Service == TroubleCodeInformationService) && (_parameters.Length > 1) ? _parameters.AsSpan(0, 1) : _parameters;

    #endregion

    #region Constructors

    private protected ObdCommand(byte service, ReadOnlySpan<byte> parameters, string name, int? length, EcuAddress? target = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (length.HasValue)
            ArgumentOutOfRangeException.ThrowIfNegative(length.Value, nameof(length));

        this.Service = service;
        this._parameters = parameters.ToArray();
        this.Name = name;
        this.Length = length;
        this.Target = target;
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
/// <remarks>
/// Most manufacturers offer more data than the standard defines, usually with the service 22 and a number with two bytes, or on some older cars with the service 21 and a single byte.
/// These numbers, their meaning and the <see cref="EcuAddress"/> are different for each car, so they have to come from the app. Some ECUs only answer in a special diagnostic session. The library never starts one by itself, because it can change how the ECU behaves.
/// </remarks>
/// <typeparam name="T">The type of the value in the response.</typeparam>
/// <example>
/// <code>
/// // The number, the formula and the address are only an example.
/// public static readonly ObdCommand&lt;Temperature&gt; TransmissionTemperature = new(0x22, [0x19, 0x40], "Transmission temperature", 1, d => Temperature.FromCelsius(d[0] - 40), new EcuAddress(0x7E1));
/// </code>
/// </example>
public sealed class ObdCommand<T> : ObdCommand, IObdDecoder<T>
{
    #region Properties & Fields

    private readonly Func<ObdData, T> _decode;

    #endregion

    #region Constructors

    /// <summary>
    /// Defines a command.
    /// </summary>
    /// <param name="service">The service (also called mode) the command belongs to. Commands that are not known to only read data have to be allowed with <see cref="ObdClientOptions.AllowUnrestrictedCommands"/>, see <see cref="ObdCommand.OnlyReads"/>.</param>
    /// <param name="parameters">The bytes that are sent after the service.</param>
    /// <param name="name">The name of the command.</param>
    /// <param name="length">The number of data bytes in the response, not counting the repeated service and parameters, or <c>null</c> if it is unknown or differs between responses.
    /// With the service 19 only the first parameter is repeated. With commands that are not known to only read data, everything after the service belongs to the data, including repeated parameters.</param>
    /// <param name="decode">The function that reads the value from the data bytes.</param>
    /// <param name="target">The ECU the command is meant for, or <c>null</c> if all ECUs that are responsible for emissions should answer.</param>
    public ObdCommand(byte service, ReadOnlySpan<byte> parameters, string name, int? length, Func<ObdData, T> decode, EcuAddress? target = null)
        : base(service, parameters, name, length, target)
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