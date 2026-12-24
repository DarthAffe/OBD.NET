using System;
using System.Collections.Generic;
using System.Linq;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// An ECU of a car with CAN. It answers requests for one or several PIDs, and also knows which ones it supports.
/// </summary>
/// <param name="id">The ID it answers with, for example <c>0x7E8</c> or <c>0x18DAF110</c>.</param>
internal sealed class SimulatedEcu(uint id)
{
    #region Constants

    private const byte Padding = 0x55;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the data bytes of all PIDs the ECU supports.
    /// </summary>
    public Dictionary<byte, byte[]> Values { get; } = [];

    /// <summary>
    /// Gets or sets a function that replaces the answer to a combined request. It gets the requested PIDs and returns the whole message, or <c>null</c> to not answer.
    /// </summary>
    public Func<byte[], byte[]?>? AnswerCombined { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the ECU doesn't answer at the moment.
    /// </summary>
    public bool IsSilent { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the ECU ignores requests that are only sent to it.
    /// </summary>
    public bool OnlyAnswersAll { get; set; }

    #endregion

    #region Methods

    /// <summary>
    /// Checks if a request is for this ECU.
    /// </summary>
    /// <param name="header">The header as it is given to the adapter, or <c>null</c> if the request is for all ECUs.</param>
    public bool IsAddressedBy(string? header) => (header == null) || (!OnlyAnswersAll && (header == (id <= 0x7FF ? $"{id - 8:X3}" : $"DA{id & 0xFF:X2}F1")));

    /// <summary>
    /// Returns the lines the adapter shows for the answer to a request.
    /// </summary>
    public string[] Answer(byte[] ids)
    {
        if (IsSilent)
            return [];

        byte[]? message = (ids.Length > 1) && (AnswerCombined != null) ? AnswerCombined(ids) : CreateAnswer(ids);
        return message == null ? [] : [.. CreateFrames(message).Select(x => $"{id:X3}{Convert.ToHexString(x)}")];
    }

    /// <summary>
    /// Returns the regular answer, which contains the supported PIDs in the given order, or <c>null</c> if there are none.
    /// </summary>
    public byte[]? CreateAnswer(byte[] ids)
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