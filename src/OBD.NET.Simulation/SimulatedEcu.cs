using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using OBD.NET.Commands;

namespace OBD.NET.Simulation;

/// <summary>
/// An ECU of a car with CAN. It answers requests for one or several PIDs, and also tells which ones it supports. It can have data of the manufacturer, too.
/// </summary>
/// <remarks>
/// See <see cref="SimulatedAdapter"/> for an example. The values and settings can be changed at any time, also while a client is connected.
/// </remarks>
public sealed class SimulatedEcu
{
    #region Constants

    private const uint AdapterId = 0x18DAF1F1;
    private const byte Padding = 0x55;
    private const byte PositiveResponse = 0x40;
    private const byte NegativeResponse = 0x7F;
    private const byte LiveDataService = 0x01;
    private const byte ManufacturerService = 0x22;
    private const byte IncorrectLength = 0x13;
    private const byte RequestOutOfRange = 0x31;

    #endregion

    #region Properties & Fields

    private readonly EcuAddress _address;

    /// <summary>
    /// Gets the ID the ECU answers with. This is the same as <see cref="Reading{T}.Ecu"/>.
    /// </summary>
    public uint Id => _address.ResponseId;

    /// <summary>
    /// Gets the data bytes of all PIDs the ECU supports.
    /// </summary>
    /// <remarks>
    /// To change a value, set a new array instead of changing the bytes of the old one.
    /// The PIDs that tell which other PIDs are supported are created automatically. Clients usually only read them once, so add all PIDs before connecting.
    /// </remarks>
    public IDictionary<byte, byte[]> Values { get; } = new ConcurrentDictionary<byte, byte[]>();

    /// <summary>
    /// Gets the data bytes the ECU returns for the numbers of the manufacturer (service 22).
    /// </summary>
    /// <remarks>
    /// To change a value, set a new array instead of changing the bytes of the old one.
    /// Requests for other numbers are rejected if they are only sent to this ECU, otherwise there is no answer. Only one number can be requested at a time.
    /// </remarks>
    /// <example>
    /// <code>
    /// ecu.ManufacturerValues[0x1940] = [0x5A]; // 22 19 40 -> 62 19 40 5A
    /// </code>
    /// </example>
    public IDictionary<ushort, byte[]> ManufacturerValues { get; } = new ConcurrentDictionary<ushort, byte[]>();

    /// <summary>
    /// Gets or sets how long the ECU takes to answer. By default it answers right away.
    /// </summary>
    /// <remarks>
    /// This isn't used for the lines set with <see cref="SimulatedAdapter.Respond"/>. See <see cref="SimulatedAdapter.CommandDelay"/> for the other delays.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public TimeSpan AnswerDelay
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
            field = value;
        }
    }

    /// <summary>
    /// Gets or sets a function that replaces the answer to a combined request. It gets the requested PIDs and returns the whole message, or <c>null</c> to not answer.
    /// </summary>
    internal Func<byte[], byte[]?>? AnswerCombined { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the ECU doesn't answer at the moment.
    /// </summary>
    public bool IsSilent { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the ECU ignores requests that are only sent to it.
    /// </summary>
    internal bool OnlyAnswersAll { get; set; }

    #endregion

    #region Constructors

    /// <summary>
    /// Creates an ECU without any values.
    /// </summary>
    /// <param name="id">The ID it answers with: <c>0x7E8</c> to <c>0x7EF</c>, or <c>0x18DAF100</c> to <c>0x18DAF1FF</c> for a car with 29 bit IDs. The engine usually is <c>0x7E8</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The OBD standard doesn't define this ID for an answer, or it belongs to the adapter (<c>0x18DAF1F1</c>).</exception>
    public SimulatedEcu(uint id)
    {
        if (id is not ((>= 0x7E8 and <= 0x7EF) or (>= 0x18DAF100 and <= 0x18DAF1FF)) or AdapterId)
            throw new ArgumentOutOfRangeException(nameof(id), $"The ID {id:X} is not defined for an answer.");

        this._address = new EcuAddress(id <= 0x7FF ? id - 8 : 0x18DA00F1 | ((id & 0xFF) << 8));
    }

    /// <summary>
    /// Creates an ECU without any values. This is needed if the manufacturer has chosen the IDs, for example <c>0x710</c> and <c>0x77A</c>. Such an ECU doesn't answer requests to all ECUs.
    /// </summary>
    /// <param name="address">The address the client has to use.</param>
    /// <exception cref="ArgumentException">The address is not meant for CAN.</exception>
    public SimulatedEcu(EcuAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.RequestId is > 0x7FF and <= 0xFFFFFF)
            throw new ArgumentException($"The address {address} is not meant for CAN.", nameof(address));

        this._address = address;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Checks if a request is for this ECU.
    /// </summary>
    /// <param name="header">The header as it is given to the adapter, or <c>null</c> if the request is for all ECUs.</param>
    internal bool IsAddressedBy(string? header) => header == null ? Id is (>= 0x7E8 and <= 0x7EF) or > 0x7FF : !OnlyAnswersAll && (header == GetHeader(_address));

    /// <summary>
    /// Returns the header the adapter has to use for requests to an ECU.
    /// </summary>
    internal static string GetHeader(EcuAddress address) => address.RequestId <= 0x7FF ? $"{address.RequestId:X3}" : $"{address.RequestId & 0xFFFFFF:X6}"; // the adapter only gets the last three bytes of an extended ID

    /// <summary>
    /// Returns the lines the adapter shows for the answer to a request.
    /// </summary>
    /// <param name="request">The service and its parameters.</param>
    /// <param name="isForAll">Whether the request is for all ECUs. They only answer it if they have something to say.</param>
    internal string[] Answer(byte[] request, bool isForAll)
    {
        if (IsSilent)
            return [];

        byte[]? message = request[0] switch
        {
            LiveDataService when (request.Length > 2) && (AnswerCombined != null) => AnswerCombined(request[1..]),
            LiveDataService => CreateAnswer(request[1..]),
            ManufacturerService => CreateManufacturerAnswer(request[1..], isForAll),
            _ => null
        };

        return message == null ? [] : [.. CreateFrames(message).Select(x => $"{Id:X3}{Convert.ToHexString(x)}")];
    }

    /// <summary>
    /// Returns the regular answer, which contains the supported PIDs in the given order, or <c>null</c> if there are none.
    /// </summary>
    internal byte[]? CreateAnswer(byte[] ids)
    {
        byte[] data = [.. ids.Select(x => (Id: x, Data: GetData(x))).Where(x => x.Data != null).SelectMany(x => (byte[])[x.Id, .. x.Data!])];
        return data.Length == 0 ? null : [LiveDataService + PositiveResponse, .. data];
    }

    private byte[]? CreateManufacturerAnswer(byte[] number, bool isForAll)
    {
        if (number.Length != sizeof(ushort))
            return [NegativeResponse, ManufacturerService, IncorrectLength];

        if (ManufacturerValues.TryGetValue(BinaryPrimitives.ReadUInt16BigEndian(number), out byte[]? data))
            return [ManufacturerService + PositiveResponse, .. number, .. data];

        return isForAll ? null : [NegativeResponse, ManufacturerService, RequestOutOfRange];
    }

    private byte[]? GetData(byte pid)
    {
        if (Values.TryGetValue(pid, out byte[]? data) || (pid % 0x20 != 0))
            return data;

        // The last bit tells if there is another list.
        byte[] list = new byte[4];
        foreach (int offset in Values.Keys.Where(x => x > pid).Select(x => Math.Min(x - pid, 0x20) - 1))
            list[offset / 8] |= (byte)(0x80 >> (offset % 8));

        return (pid == 0) || list.Any(x => x != 0) ? list : null;
    }

    private static IEnumerable<byte[]> CreateFrames(byte[] message)
    {
        if (message.Length < 8)
        {
            yield return Fill([(byte)message.Length, .. message]);
            yield break;
        }

        yield return [(byte)(0x10 | (message.Length >> 8)), (byte)message.Length, .. message[..6]];
        int number = 1;
        foreach (byte[] part in message[6..].Chunk(7))
            yield return Fill([(byte)(0x20 | (number++ & 0xF)), .. part]);
    }

    private static byte[] Fill(byte[] frame) => [.. frame, .. Enumerable.Repeat(Padding, 8 - frame.Length)];

    #endregion
}