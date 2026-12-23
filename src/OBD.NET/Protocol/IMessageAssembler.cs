using System;

namespace OBD.NET.Protocol;

/// <summary>
/// Turns the lines of the adapter into the messages of the ECUs.
/// </summary>
internal interface IMessageAssembler
{
    /// <summary>
    /// Adds a line.
    /// </summary>
    /// <param name="line">The hexadecimal digits, with or without spaces.</param>
    /// <returns><c>false</c> if the line is damaged, or if it shows that an earlier one is missing.</returns>
    bool TryAdd(ReadOnlySpan<byte> line);

    /// <summary>
    /// Has to be called after the last line.
    /// </summary>
    /// <returns><c>false</c> if there are messages with missing parts.</returns>
    bool TryComplete();
}