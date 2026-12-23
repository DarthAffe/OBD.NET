using System;

namespace OBD.NET.Commands;

/// <summary>
/// Reads the value of a command from the response of a certain car.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
internal interface IObdDecoder<T>
{
    /// <summary>
    /// Reads the value from the data bytes of a response.
    /// </summary>
    /// <param name="data">The data bytes, without the repeated service and parameters.</param>
    /// <param name="scale">The scale the car uses.</param>
    /// <returns>The value.</returns>
    T Decode(ReadOnlySpan<byte> data, SensorScale scale);
}