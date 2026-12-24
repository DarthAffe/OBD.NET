using System;
using System.Collections.Generic;
using System.Linq;

namespace OBD.NET.Simulation;

/// <summary>
/// An ECU of a car with CAN. It answers requests for one or several PIDs, and also tells which ones it supports.
/// </summary>
/// <remarks>
/// See <see cref="SimulatedAdapter"/> for an example.
/// </remarks>
public sealed class SimulatedEcu
{
    #region Constants

    private const byte Padding = 0x55;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the ID the ECU answers with. This is the same as <see cref="Reading{T}.Ecu"/>.
    /// </summary>
    public uint Id { get; }

    /// <summary>
    /// Gets the data bytes of all PIDs the ECU supports. They have to be set before connecting.
    /// </summary>
    /// <remarks>
    /// The PIDs that tell which other PIDs are supported are created automatically.
    /// </remarks>
    public IDictionary<byte, byte[]> Values { get; } = new Dictionary<byte, byte[]>();

    /// <summary>
    /// Gets or sets a function that replaces the answer to a combined request. It gets the requested PIDs and returns the whole message, or <c>null</c> to not answer.
    /// </summary>
    internal Func<byte[], byte[]?>? AnswerCombined { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the ECU doesn't answer at the moment. This can be changed at any time.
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
    /// <exception cref="ArgumentOutOfRangeException">The OBD standard doesn't define this ID for an answer.</exception>
    public SimulatedEcu(uint id)
    {
        if (id is not ((>= 0x7E8 and <= 0x7EF) or (>= 0x18DAF100 and <= 0x18DAF1FF)))
            throw new ArgumentOutOfRangeException(nameof(id), $"The ID {id:X} is not defined for an answer.");

        this.Id = id;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Checks if a request is for this ECU.
    /// </summary>
    /// <param name="header">The header as it is given to the adapter, or <c>null</c> if the request is for all ECUs.</param>
    internal bool IsAddressedBy(string? header) => (header == null) || (!OnlyAnswersAll && (header == (Id <= 0x7FF ? $"{Id - 8:X3}" : $"DA{Id & 0xFF:X2}F1")));

    /// <summary>
    /// Returns the lines the adapter shows for the answer to a request.
    /// </summary>
    internal string[] Answer(byte[] ids)
    {
        if (IsSilent)
            return [];

        byte[]? message = (ids.Length > 1) && (AnswerCombined != null) ? AnswerCombined(ids) : CreateAnswer(ids);
        return message == null ? [] : [.. CreateFrames(message).Select(x => $"{Id:X3}{Convert.ToHexString(x)}")];
    }

    /// <summary>
    /// Returns the regular answer, which contains the supported PIDs in the given order, or <c>null</c> if there are none.
    /// </summary>
    internal byte[]? CreateAnswer(byte[] ids)
    {
        byte[] data = [.. ids.Select(x => (Id: x, Data: GetData(x))).Where(x => x.Data != null).SelectMany(x => (byte[])[x.Id, .. x.Data!])];
        return data.Length == 0 ? null : [0x41, .. data];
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