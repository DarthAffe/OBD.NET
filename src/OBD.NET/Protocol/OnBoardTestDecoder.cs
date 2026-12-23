using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using OBD.NET.Values;

namespace OBD.NET.Protocol;

/// <summary>
/// Reads the results of the on-board tests. All methods expect the data without the repeated service and parameters.
/// </summary>
internal static class OnBoardTestDecoder
{
    #region Constants

    private const int BlockSize = 0x20;

    #endregion

    #region Methods

    /// <summary>
    /// Reads which tests an ECU has.
    /// </summary>
    /// <param name="start">The requested number. The first bit belongs to the next one.</param>
    /// <param name="data">Four bytes. Cars without CAN send an additional one in front of them for service 06.</param>
    /// <returns>The numbers of the tests. The last one of a list only tells if there is another list.</returns>
    public static List<byte> DecodeList(byte start, ReadOnlySpan<byte> data)
    {
        if (data.Length is not (4 or 5))
            throw CreateException(nameof(data));

        uint bits = BinaryPrimitives.ReadUInt32BigEndian(data[^4..]);
        List<byte> ids = [];
        for (int i = 1; i <= BlockSize; i++)
            if (((bits >> (BlockSize - i)) & 1) != 0 && (start + i <= byte.MaxValue))
                ids.Add((byte)(start + i));

        return ids;
    }

    /// <summary>
    /// Reads the results of one system of a car with CAN.
    /// </summary>
    /// <param name="monitorId">The number of the system.</param>
    /// <param name="data">The results. Each one repeats the number of the system, except for the first, where it was part of the request.</param>
    /// <returns>The results.</returns>
    public static OnBoardTestResult[] DecodeCan(byte monitorId, ReadOnlySpan<byte> data)
    {
        const int Length = 8;
        const int Distance = Length + 1;

        if (data.Length % Distance != Length)
            throw CreateException(nameof(data));

        OnBoardTestResult[] results = new OnBoardTestResult[(data.Length + 1) / Distance];
        for (int i = 0; i < results.Length; i++)
        {
            if ((i > 0) && (data[(i * Distance) - 1] != monitorId))
                throw CreateException(nameof(data));

            ReadOnlySpan<byte> result = data.Slice(i * Distance, Length);
            byte testId = result[0];
            byte scaleId = result[1];
            string name = $"{GetMonitorName(monitorId)}, {GetTestName(testId)}";
            results[i] = Create(name, monitorId, testId, null, OnBoardTestScale.Get(scaleId), Read(result[2..]), Read(result[4..]), Read(result[6..]));

            int Read(ReadOnlySpan<byte> bytes) => scaleId >= 0x80 ? BinaryPrimitives.ReadInt16BigEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);
        }

        return results;
    }

    /// <summary>
    /// Reads a result of a car without CAN. Only the manufacturer knows its meaning and unit.
    /// </summary>
    /// <param name="testId">The number of the test.</param>
    /// <param name="data">The result.</param>
    /// <returns>The result. It has only one limit, see <see cref="Merge"/>.</returns>
    public static OnBoardTestResult DecodeSerial(byte testId, ReadOnlySpan<byte> data)
    {
        if (data.Length != 5)
            throw CreateException(nameof(data));

        // The first bit tells which limit it is.
        byte componentId = (byte)(data[0] & 0x7F);
        int limit = BinaryPrimitives.ReadUInt16BigEndian(data[3..]);
        bool isMinimum = (data[0] & 0x80) != 0;
        return Create($"Test {testId:X2}, component {componentId:X2}", null, testId, componentId, new OnBoardTestScale(null),
                      BinaryPrimitives.ReadUInt16BigEndian(data[1..]), isMinimum ? limit : null, isMinimum ? null : limit);
    }

    /// <summary>
    /// Reads the result of an oxygen sensor of a car without CAN.
    /// </summary>
    /// <param name="monitorId">The number a car with CAN would use for the sensor.</param>
    /// <param name="testId">The number of the test.</param>
    /// <param name="data">The value, followed by the limits if it isn't a constant.</param>
    /// <returns>The result.</returns>
    public static OnBoardTestResult DecodeOxygenSensor(byte monitorId, byte testId, ReadOnlySpan<byte> data)
    {
        if (data.Length is not (1 or 3))
            throw CreateException(nameof(data));

        bool hasLimits = data.Length == 3;
        return Create($"{GetMonitorName(monitorId)}, {GetTestName(testId)}", monitorId, testId, null, OnBoardTestScale.GetForOxygenSensor(testId),
                      data[0], hasLimits ? data[1] : null, hasLimits ? data[2] : null);
    }

    /// <summary>
    /// Joins results that belong together. Cars without CAN send two if a test has both limits.
    /// </summary>
    /// <param name="results">The results of one test and one ECU.</param>
    /// <returns>The results, without repeated ones.</returns>
    public static List<OnBoardTestResult> Merge(IEnumerable<OnBoardTestResult> results)
    {
        List<OnBoardTestResult> merged = [];
        foreach (OnBoardTestResult result in results)
        {
            if (merged.Contains(result))
                continue;

            int index = result.ComponentId == null ? -1 : merged.FindIndex(x => IsOtherLimit(x, result));
            if (index < 0)
            {
                merged.Add(result);
                continue;
            }

            OnBoardTestResult other = merged[index];
            merged[index] = other with
            {
                Minimum = other.Minimum ?? result.Minimum,
                Maximum = other.Maximum ?? result.Maximum,
                Status = other.Status > result.Status ? other.Status : result.Status
            };
        }

        return merged;
    }

    private static bool IsOtherLimit(OnBoardTestResult first, OnBoardTestResult second)
        => (first.ComponentId == second.ComponentId) && first.Value.Equals(second.Value)
        && ((first.Minimum == null) == (second.Maximum == null)) && ((first.Maximum == null) == (second.Minimum == null));

    private static OnBoardTestResult Create(string name, byte? monitorId, byte testId, byte? componentId, OnBoardTestScale scale, int value, int? minimum, int? maximum)
    {
        // The standard requires zeros until the test was completed. A minimum of zero with a value of zero isn't a useful result either.
        OnBoardTestStatus status = OnBoardTestStatus.Unknown;
        if ((value != 0) || (minimum is not (null or 0)) || (maximum is not (null or 0)))
        {
            if ((value < minimum) || (value > maximum))
                status = OnBoardTestStatus.Failed;
            else if ((minimum != null) || (maximum != null))
                status = OnBoardTestStatus.Passed;
        }

        return new OnBoardTestResult(name, monitorId, testId, componentId, scale.Convert(value), Convert(minimum), Convert(maximum), scale.Unit, status);

        double? Convert(int? limit) => limit.HasValue ? scale.Convert(limit.Value) : null;
    }

    // The standard has added more since 2002, but there is no public source for them.
    private static string GetMonitorName(byte id) => id switch
    {
        >= 0x01 and <= 0x10 => $"Oxygen sensor {GetSensor(id - 0x01)}",
        >= 0x21 and <= 0x24 => $"Catalyst bank {id - 0x20}",
        >= 0x31 and <= 0x34 => $"EGR bank {id - 0x30}",
        0x39 => "Evaporative system (cap off)",
        0x3A => "Evaporative system (0.09 inch leak)",
        0x3B => "Evaporative system (0.04 inch leak)",
        0x3C => "Evaporative system (0.02 inch leak)",
        0x3D => "Purge flow",
        >= 0x41 and <= 0x50 => $"Oxygen sensor heater {GetSensor(id - 0x41)}",
        >= 0x61 and <= 0x64 => $"Heated catalyst bank {id - 0x60}",
        >= 0x71 and <= 0x74 => $"Secondary air system {id - 0x70}",
        >= 0x81 and <= 0x84 => $"Fuel system bank {id - 0x80}",
        0xA1 => "Misfire",
        >= 0xA2 and <= 0xAD => $"Misfire cylinder {id - 0xA1}",
        _ => $"Monitor {id:X2}"
    };

    private static string GetSensor(int index) => $"bank {(index / 4) + 1} sensor {(index % 4) + 1}";

    private static string GetTestName(byte id) => id switch
    {
        0x01 => "rich to lean threshold voltage",
        0x02 => "lean to rich threshold voltage",
        0x03 => "low voltage for switch time",
        0x04 => "high voltage for switch time",
        0x05 => "rich to lean switch time",
        0x06 => "lean to rich switch time",
        0x07 => "minimum voltage",
        0x08 => "maximum voltage",
        0x09 => "time between transitions",
        0x0A => "period",
        0x0B => "average count of the last ten driving cycles",
        0x0C => "count of the last or current driving cycle",
        _ => $"test {id:X2}"
    };

    private static ArgumentException CreateException(string parameterName) => new("The data doesn't have the expected length, or a result belongs to another system.", parameterName);

    #endregion
}