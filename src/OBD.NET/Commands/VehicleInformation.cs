using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using OBD.NET.Values;

namespace OBD.NET.Commands;

/// <summary>
/// Contains the commands that read information about the car itself (service 09).
/// </summary>
/// <remarks>
/// Many cars only support some of them, so use <see cref="ObdClient.TryQuery{T}(ObdCommand{T}, out Reading{T}, System.Threading.CancellationToken)"/> if this isn't certain.
/// Usually every ECU has its own information, which <see cref="ObdClient.QueryAll{T}(ObdCommand{T}, System.Threading.CancellationToken)"/> returns.
/// </remarks>
/// <example>
/// <code>
/// foreach (Reading&lt;IReadOnlyList&lt;string&gt;&gt; ecu in client.QueryAll(VehicleInformation.CalibrationIds))
///     Console.WriteLine($"{ecu.Ecu:X}: {string.Join(", ", ecu.Value)}");
/// </code>
/// </example>
public static class VehicleInformation
{
    #region Constants

    private const byte Service = 0x09;

    private const int VinLength = 17;
    private const int OldVinLength = 20;
    private const int CalibrationIdLength = 16;
    private const int EcuNameLength = 20;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// 02 - The vehicle identification number (VIN). It is empty if the ECU doesn't know it. <see cref="ObdClient.ReadVin"/> reads it from the first ECU that does.
    /// </summary>
    /// <remarks>
    /// The VIN identifies a single car and therefore often its owner, so treat it as personal data. It is returned as the car has sent it and not checked.
    /// </remarks>
    public static readonly ObdCommand<string> Vin = new(Service, [0x02], "Vehicle identification number", null, d => DecodeVin(d.Bytes));

    /// <summary>
    /// 04 - The IDs of the software and calibrations of the ECU.
    /// </summary>
    public static readonly ObdCommand<IReadOnlyList<string>> CalibrationIds = new(Service, [0x04], "Calibration IDs", null, d => DecodeCalibrationIds(d.Bytes));

    /// <summary>
    /// 06 - The checksums (CVN) of the software and calibrations of the ECU, in the same order as the <see cref="CalibrationIds"/>. They are usually written as eight hexadecimal digits.
    /// </summary>
    /// <remarks>
    /// Some cars calculate them only on request, which can take a while.
    /// </remarks>
    public static readonly ObdCommand<IReadOnlyList<uint>> CalibrationVerificationNumbers
        = new(Service, [0x06], "Calibration verification numbers", null, d => DecodeCalibrationVerificationNumbers(d.Bytes));

    /// <summary>
    /// 08 - How often the car has tested its emission control. Only for gasoline engines.
    /// </summary>
    public static readonly ObdCommand<InUsePerformance> GasolineInUsePerformance = new(Service, [0x08], "In-use performance of a gasoline engine", null, d => DecodeInUsePerformance(d.Bytes,
    [
        PerformanceMonitor.CatalystBank1,
        PerformanceMonitor.CatalystBank2,
        PerformanceMonitor.OxygenSensorBank1,
        PerformanceMonitor.OxygenSensorBank2,
        PerformanceMonitor.Egr,
        PerformanceMonitor.SecondaryAirSystem,
        PerformanceMonitor.EvaporativeSystem,
        PerformanceMonitor.SecondaryOxygenSensorBank1,
        PerformanceMonitor.SecondaryOxygenSensorBank2
    ]));

    /// <summary>
    /// 0A - The name of the ECU.
    /// </summary>
    public static readonly ObdCommand<string> EcuName = new(Service, [0x0A], "ECU name", null, d => ReadText(GetSingleItem(d.Bytes, EcuNameLength)));

    /// <summary>
    /// 0B - How often the car has tested its emission control. Only for diesel engines.
    /// </summary>
    public static readonly ObdCommand<InUsePerformance> DieselInUsePerformance = new(Service, [0x0B], "In-use performance of a diesel engine", null, d => DecodeInUsePerformance(d.Bytes,
    [
        PerformanceMonitor.NmhcCatalyst,
        PerformanceMonitor.NoxCatalyst,
        PerformanceMonitor.NoxAdsorber,
        PerformanceMonitor.DieselParticulateFilter,
        PerformanceMonitor.ExhaustGasSensor,
        PerformanceMonitor.Egr,
        PerformanceMonitor.BoostPressure,
        PerformanceMonitor.FuelSystem
    ]));

    #endregion

    #region Methods

    // The older protocols fill the first of the five messages with zeros.
    private static string DecodeVin(ReadOnlySpan<byte> data) => ReadText(data.Length == OldVinLength ? data : GetSingleItem(data, VinLength));

    private static string[] DecodeCalibrationIds(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> items = GetItems(data, CalibrationIdLength, 1);
        string[] ids = new string[items.Length / CalibrationIdLength];
        for (int i = 0; i < ids.Length; i++)
            ids[i] = ReadText(items.Slice(i * CalibrationIdLength, CalibrationIdLength));

        return ids;
    }

    private static uint[] DecodeCalibrationVerificationNumbers(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> items = GetItems(data, sizeof(uint), 1);
        uint[] numbers = new uint[items.Length / sizeof(uint)];
        for (int i = 0; i < numbers.Length; i++)
            numbers[i] = BinaryPrimitives.ReadUInt32BigEndian(items[(i * sizeof(uint))..]);

        return numbers;
    }

    // The first pair of counters is for the whole car, every other one for a test. Newer cars could have more than the ones that are known here.
    private static InUsePerformance DecodeInUsePerformance(ReadOnlySpan<byte> data, ReadOnlySpan<PerformanceMonitor> monitors)
    {
        const int PairLength = 2 * sizeof(ushort);

        ReadOnlySpan<byte> items = GetItems(data, PairLength, 2);
        MonitorPerformance[] performances = new MonitorPerformance[Math.Min((items.Length / PairLength) - 1, monitors.Length)];
        for (int i = 0; i < performances.Length; i++)
        {
            ReadOnlySpan<byte> pair = items[((i + 1) * PairLength)..];
            performances[i] = new MonitorPerformance(monitors[i], BinaryPrimitives.ReadUInt16BigEndian(pair), BinaryPrimitives.ReadUInt16BigEndian(pair[sizeof(ushort)..]));
        }

        return new InUsePerformance(BinaryPrimitives.ReadUInt16BigEndian(items), BinaryPrimitives.ReadUInt16BigEndian(items[sizeof(ushort)..]), performances);
    }

    // With CAN there is a byte with the number of items in front of them, with the older protocols there are only the items. The length tells which one it is.
    // If the last message of an older protocol is missing, this only notices it for items that need more than one.
    private static ReadOnlySpan<byte> GetItems(ReadOnlySpan<byte> data, int blockLength, int itemsPerBlock)
    {
        int blockCount = data.Length / blockLength;
        ReadOnlySpan<byte> items = data[(data.Length % blockLength)..];
        bool isValid = (data.Length % blockLength) switch
        {
            0 => true,
            1 => data[0] == blockCount * itemsPerBlock,
            _ => false
        };

        return isValid && (blockCount > 0) ? items : throw CreateException(nameof(data));
    }

    private static ReadOnlySpan<byte> GetSingleItem(ReadOnlySpan<byte> data, int length)
    {
        ReadOnlySpan<byte> item = GetItems(data, length, 1);
        return item.Length == length ? item : throw CreateException(nameof(data));
    }

    private static ArgumentException CreateException(string parameterName) => new("The data doesn't have the expected length, or the number of items is wrong.", parameterName);

    // Unused characters are zero, also in the middle of ECU names. Memory that was never written contains FF.
    private static string ReadText(ReadOnlySpan<byte> data)
    {
        StringBuilder text = new(data.Length);
        foreach (byte value in data)
            if (value is not (0x00 or 0xFF))
                text.Append(value is >= (byte)' ' and <= (byte)'~' ? (char)value : '?');

        return text.ToString().Trim();
    }

    #endregion
}