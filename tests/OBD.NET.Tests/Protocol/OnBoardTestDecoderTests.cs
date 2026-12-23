using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Protocol;
using OBD.NET.Values;

namespace OBD.NET.Tests.Protocol;

[TestClass]
public class OnBoardTestDecoderTests
{
    #region Methods - Lists

    [TestMethod]
    [DataRow(0x00, "C0 00 00 01", "01 02 20")]
    [DataRow(0x20, "80 00 00 00", "21")]
    [DataRow(0x20, "FF 80 00 00 00", "21")]
    [DataRow(0xE0, "80 00 00 03", "E1 FF")]
    [DataRow(0x00, "00 00 00 00", "")]
    public void Reads_the_list_of_tests(int start, string data, string expected)
        => Assert.AreEqual(expected, string.Join(' ', OnBoardTestDecoder.DecodeList((byte)start, Parse(data)).Select(x => $"{x:X2}")));

    [TestMethod]
    [DataRow("")]
    [DataRow("C0 00 00")]
    [DataRow("FF C0 00 00 01 00")]
    public void Refuses_lists_with_a_wrong_length(string data) => Assert.ThrowsExactly<ArgumentException>(() => OnBoardTestDecoder.DecodeList(0, Parse(data)));

    #endregion

    #region Methods - CAN

    [TestMethod]
    public void Reads_several_results_of_one_system()
    {
        // 0.365 V and 0.072 s, with limits
        OnBoardTestResult[] results = OnBoardTestDecoder.DecodeCan(0x01, Parse("07 0B 01 6D 00 00 01 C2 01 05 10 00 48 00 00 00 64"));

        Assert.HasCount(2, results);
        Assert.AreEqual(new OnBoardTestResult("Oxygen sensor bank 1 sensor 1, minimum voltage", 0x01, 0x07, null, 0.365, 0, 0.45, "V", OnBoardTestStatus.Passed), results[0]);
        Assert.AreEqual(new OnBoardTestResult("Oxygen sensor bank 1 sensor 1, rich to lean switch time", 0x01, 0x05, null, 0.072, 0, 0.1, "s", OnBoardTestStatus.Passed), results[1]);
    }

    [TestMethod]
    [DataRow("00 05 00 01 00 0A", OnBoardTestStatus.Passed)]
    [DataRow("00 01 00 01 00 0A", OnBoardTestStatus.Passed)]
    [DataRow("00 0A 00 01 00 0A", OnBoardTestStatus.Passed)]
    [DataRow("00 00 00 01 00 0A", OnBoardTestStatus.Failed)]
    [DataRow("00 0B 00 01 00 0A", OnBoardTestStatus.Failed)]
    [DataRow("00 00 00 00 00 0A", OnBoardTestStatus.Passed)]
    [DataRow("00 01 00 00 00 00", OnBoardTestStatus.Failed)]
    [DataRow("00 00 00 00 00 00", OnBoardTestStatus.Unknown)]
    public void Compares_the_value_with_the_limits(string numbers, OnBoardTestStatus expected)
        => Assert.AreEqual(expected, OnBoardTestDecoder.DecodeCan(0x21, Parse($"80 01 {numbers}")).Single().Status);

    [TestMethod]
    public void Compares_signed_numbers()
    {
        // -10, allowed are -20 to 5
        OnBoardTestResult result = OnBoardTestDecoder.DecodeCan(0x3D, Parse("80 81 FF F6 FF EC 00 05")).Single();

        Assert.AreEqual(new OnBoardTestResult("Purge flow, test 80", 0x3D, 0x80, null, -10, -20, 5, "", OnBoardTestStatus.Passed), result);
    }

    [TestMethod]
    public void Compares_zeros_that_are_shown_as_something_else()
    {
        // Zero is -40 °C, but it still means that the test wasn't completed.
        OnBoardTestResult result = OnBoardTestDecoder.DecodeCan(0x21, Parse("80 16 00 00 00 00 00 00")).Single();

        Assert.AreEqual(-40, result.Value);
        Assert.AreEqual(OnBoardTestStatus.Unknown, result.Status);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("80 01 00 05 00 01 00")]
    [DataRow("80 01 00 05 00 01 00 0A 21")]
    [DataRow("80 01 00 05 00 01 00 0A 22 81 01 00 05 00 01 00 0A")]
    public void Refuses_damaged_results(string data) => Assert.ThrowsExactly<ArgumentException>(() => OnBoardTestDecoder.DecodeCan(0x21, Parse(data)));

    [TestMethod]
    [DataRow(0x01, "Oxygen sensor bank 1 sensor 1")]
    [DataRow(0x04, "Oxygen sensor bank 1 sensor 4")]
    [DataRow(0x05, "Oxygen sensor bank 2 sensor 1")]
    [DataRow(0x10, "Oxygen sensor bank 4 sensor 4")]
    [DataRow(0x11, "Monitor 11")]
    [DataRow(0x21, "Catalyst bank 1")]
    [DataRow(0x24, "Catalyst bank 4")]
    [DataRow(0x25, "Monitor 25")]
    [DataRow(0x31, "EGR bank 1")]
    [DataRow(0x35, "Monitor 35")]
    [DataRow(0x39, "Evaporative system (cap off)")]
    [DataRow(0x3A, "Evaporative system (0.09 inch leak)")]
    [DataRow(0x3B, "Evaporative system (0.04 inch leak)")]
    [DataRow(0x3C, "Evaporative system (0.02 inch leak)")]
    [DataRow(0x3D, "Purge flow")]
    [DataRow(0x41, "Oxygen sensor heater bank 1 sensor 1")]
    [DataRow(0x50, "Oxygen sensor heater bank 4 sensor 4")]
    [DataRow(0x61, "Heated catalyst bank 1")]
    [DataRow(0x72, "Secondary air system 2")]
    [DataRow(0x82, "Fuel system bank 2")]
    [DataRow(0xA1, "Misfire")]
    [DataRow(0xA2, "Misfire cylinder 1")]
    [DataRow(0xAD, "Misfire cylinder 12")]
    [DataRow(0xAE, "Monitor AE")]
    public void Knows_the_names_of_the_systems(int id, string expected)
        => Assert.AreEqual($"{expected}, test 80", OnBoardTestDecoder.DecodeCan((byte)id, Parse("80 01 00 05 00 01 00 0A")).Single().Name);

    #endregion

    #region Methods - Units

    // The highest and lowest numbers, as printed in the standard. It rounds some of them.
    [TestMethod]
    [DataRow(0x01, 65535, "")]
    [DataRow(0x02, 6553.5, "")]
    [DataRow(0x03, 655.35, "")]
    [DataRow(0x04, 65.535, "")]
    [DataRow(0x05, 1.999, "")]
    [DataRow(0x06, 19.988, "")]
    [DataRow(0x07, 16383.75, "rpm")]
    [DataRow(0x08, 655.35, "km/h")]
    [DataRow(0x09, 65535, "km/h")]
    [DataRow(0x0A, 7.995, "V")]
    [DataRow(0x0B, 65.535, "V")]
    [DataRow(0x0C, 655.35, "V")]
    [DataRow(0x0D, 255.996, "mA")]
    [DataRow(0x0E, 65.535, "A")]
    [DataRow(0x0F, 655.35, "A")]
    [DataRow(0x10, 65.535, "s")]
    [DataRow(0x11, 6553.5, "s")]
    [DataRow(0x12, 65535, "s")]
    [DataRow(0x13, 65.535, "Ω")]
    [DataRow(0x14, 65535, "Ω")]
    [DataRow(0x15, 65535000, "Ω")]
    [DataRow(0x16, 6513.5, "°C")]
    [DataRow(0x17, 655.35, "kPa")]
    [DataRow(0x18, 766.76, "kPa")]
    [DataRow(0x19, 5177.265, "kPa")]
    [DataRow(0x1A, 65535, "kPa")]
    [DataRow(0x1B, 655350, "kPa")]
    [DataRow(0x1C, 655.35, "°")]
    [DataRow(0x1D, 32767.5, "°")]
    [DataRow(0x1E, 1.999, "λ")]
    [DataRow(0x1F, 3276.75, "")]
    [DataRow(0x20, 255.996, "")]
    [DataRow(0x21, 65.535, "Hz")]
    [DataRow(0x22, 65535, "Hz")]
    [DataRow(0x23, 65535000, "Hz")]
    [DataRow(0x24, 65535, "")]
    [DataRow(0x25, 65535, "km")]
    [DataRow(0x26, 6.5535, "V/ms")]
    [DataRow(0x27, 655.35, "g/s")]
    [DataRow(0x28, 65535, "g/s")]
    [DataRow(0x29, 16383.75, "Pa/s")]
    [DataRow(0x2A, 65.535, "kg/h")]
    [DataRow(0x2B, 65535, "")]
    [DataRow(0x2C, 655.35, "g")]
    [DataRow(0x2D, 655.35, "mg")]
    [DataRow(0x2E, 65535, "")]
    [DataRow(0x2F, 655.35, "%")]
    [DataRow(0x30, 100.006, "%")]
    [DataRow(0x31, 65.535, "L")]
    [DataRow(0x32, 50.770, "mm")]
    [DataRow(0x33, 15.9998, "λ")]
    [DataRow(0x34, 65535, null)]
    [DataRow(0x00, 65535, null)]
    public void Converts_unsigned_numbers(int scaleId, double expected, string? unit) => AssertScale(scaleId, "FF FF", expected, unit);

    [TestMethod]
    [DataRow(0x81, -32768, "")]
    [DataRow(0x82, -3276.8, "")]
    [DataRow(0x83, -327.68, "")]
    [DataRow(0x84, -32.768, "")]
    [DataRow(0x85, -0.9994, "")]
    [DataRow(0x86, -9.994, "")]
    [DataRow(0x8A, -3.9977, "V")]
    [DataRow(0x8B, -32.768, "V")]
    [DataRow(0x8C, -327.68, "V")]
    [DataRow(0x8D, -128, "mA")]
    [DataRow(0x8E, -32.768, "A")]
    [DataRow(0x90, -32.768, "s")]
    [DataRow(0x96, -3276.8, "°C")]
    [DataRow(0x9C, -327.68, "°")]
    [DataRow(0x9D, -16384, "°")]
    [DataRow(0xA8, -32768, "g/s")]
    [DataRow(0xA9, -8192, "Pa/s")]
    [DataRow(0xAF, -327.68, "%")]
    [DataRow(0xB0, -100.008, "%")]
    [DataRow(0xFD, -32.768, "kPa")]
    [DataRow(0xFE, -8192, "Pa")]
    [DataRow(0x87, -32768, null)]
    public void Converts_signed_numbers(int scaleId, double expected, string? unit) => AssertScale(scaleId, "80 00", expected, unit);

    [TestMethod]
    public void Converts_without_rounding_errors()
        => Assert.AreEqual(0.3, OnBoardTestDecoder.DecodeCan(0x21, Parse("80 02 00 03 00 00 00 0A")).Single().Value);

    #endregion

    #region Methods - Older cars

    [TestMethod]
    [DataRow("84 00 10 00 00", 0x04, 0x10, 0, null, OnBoardTestStatus.Passed)]
    [DataRow("16 00 32 00 20", 0x16, 0x32, null, 0x20, OnBoardTestStatus.Failed)]
    [DataRow("96 00 10 00 20", 0x16, 0x10, 0x20, null, OnBoardTestStatus.Failed)]
    [DataRow("16 FF FE FF FF", 0x16, 0xFFFE, null, 0xFFFF, OnBoardTestStatus.Passed)]
    [DataRow("16 00 00 00 00", 0x16, 0, null, 0, OnBoardTestStatus.Unknown)]
    public void Reads_results_of_older_cars(string data, int componentId, int value, int? minimum, int? maximum, OnBoardTestStatus status)
        => Assert.AreEqual(new OnBoardTestResult($"Test 02, component {componentId:X2}", null, 0x02, (byte)componentId, value, minimum, maximum, null, status),
                           OnBoardTestDecoder.DecodeSerial(0x02, Parse(data)));

    [TestMethod]
    [DataRow("84 00 10 00")]
    [DataRow("84 00 10 00 00 00")]
    public void Refuses_damaged_results_of_older_cars(string data) => Assert.ThrowsExactly<ArgumentException>(() => OnBoardTestDecoder.DecodeSerial(0x02, Parse(data)));

    [TestMethod]
    [DataRow("84 00 30 00 20|04 00 30 00 40", "48 (32 to 64), Passed")]
    [DataRow("04 00 30 00 40|84 00 30 00 20", "48 (32 to 64), Passed")]
    [DataRow("84 00 10 00 20|04 00 10 00 40", "16 (32 to 64), Failed")]
    [DataRow("04 00 50 00 40|84 00 50 00 20", "80 (32 to 64), Failed")]
    [DataRow("84 00 50 00 20|04 00 50 00 40", "80 (32 to 64), Failed")]
    [DataRow("04 00 00 00 40|84 00 00 00 00", "0 (0 to 64), Passed")]
    [DataRow("04 00 30 00 40|04 00 30 00 40", "48 (at most 64), Passed")]
    [DataRow("84 00 30 00 20|05 00 30 00 40", "48 (at least 32), Passed|48 (at most 64), Passed")]
    [DataRow("84 00 30 00 20|04 00 31 00 40", "48 (at least 32), Passed|49 (at most 64), Passed")]
    [DataRow("84 00 30 00 20|84 00 30 00 10", "48 (at least 32), Passed|48 (at least 16), Passed")]
    [DataRow("84 00 30 00 20|04 00 30 00 40|84 00 30 00 10", "48 (32 to 64), Passed|48 (at least 16), Passed")]
    public void Joins_both_limits_of_a_test(string messages, string expected)
    {
        List<OnBoardTestResult> results = OnBoardTestDecoder.Merge(messages.Split('|').Select(x => OnBoardTestDecoder.DecodeSerial(0x02, Parse(x))));

        Assert.AreEqual(expected, string.Join('|', results.Select(x => x.ToString().Split(": ")[1])));
    }

    [TestMethod]
    [DataRow(0x01, "5A", 0.45, null, null, "V", "rich to lean threshold voltage", OnBoardTestStatus.Unknown)]
    [DataRow(0x05, "12 00 19", 0.072, 0.0, 0.1, "s", "rich to lean switch time", OnBoardTestStatus.Passed)]
    [DataRow(0x06, "1A 00 19", 0.104, 0.0, 0.1, "s", "lean to rich switch time", OnBoardTestStatus.Failed)]
    [DataRow(0x08, "B4 82 FF", 0.9, 0.65, 1.275, "V", "maximum voltage", OnBoardTestStatus.Passed)]
    [DataRow(0x0A, "FF 00 FF", 10.2, 0.0, 10.2, "s", "period", OnBoardTestStatus.Passed)]
    [DataRow(0x21, "FF 00 FF", 1.02, 0.0, 1.02, "s", "test 21", OnBoardTestStatus.Passed)]
    [DataRow(0x30, "FF 00 FF", 10.2, 0.0, 10.2, "s", "test 30", OnBoardTestStatus.Passed)]
    [DataRow(0x41, "FF 00 FF", 1.275, 0.0, 1.275, "V", "test 41", OnBoardTestStatus.Passed)]
    [DataRow(0x50, "FF 00 FF", 12.75, 0.0, 12.75, "V", "test 50", OnBoardTestStatus.Passed)]
    [DataRow(0x61, "FF 00 FF", 25.5, 0.0, 25.5, "Hz", "test 61", OnBoardTestStatus.Passed)]
    [DataRow(0x70, "FF 00 FF", 255.0, 0.0, 255.0, "", "test 70", OnBoardTestStatus.Passed)]
    [DataRow(0x81, "FF 00 FF", 255.0, 0.0, 255.0, null, "test 81", OnBoardTestStatus.Passed)]
    public void Reads_the_oxygen_sensors_of_older_cars(int testId, string data, double value, double? minimum, double? maximum, string? unit, string name, OnBoardTestStatus status)
        => Assert.AreEqual(new OnBoardTestResult($"Oxygen sensor bank 2 sensor 1, {name}", 0x05, (byte)testId, null, value, minimum, maximum, unit, status),
                           OnBoardTestDecoder.DecodeOxygenSensor(0x05, (byte)testId, Parse(data)));

    [TestMethod]
    [DataRow("")]
    [DataRow("12 00")]
    [DataRow("12 00 19 00")]
    public void Refuses_damaged_results_of_oxygen_sensors(string data) => Assert.ThrowsExactly<ArgumentException>(() => OnBoardTestDecoder.DecodeOxygenSensor(0x05, 0x05, Parse(data)));

    #endregion

    #region Methods

    private static void AssertScale(int scaleId, string number, double expected, string? unit)
    {
        OnBoardTestResult result = OnBoardTestDecoder.DecodeCan(0x21, Parse($"80 {scaleId:X2} {number} {number} {number}")).Single();

        Assert.AreEqual(expected, result.Value, Math.Abs(expected) * 0.0005);
        Assert.AreEqual(result.Value, result.Minimum);
        Assert.AreEqual(result.Value, result.Maximum);
        Assert.AreEqual(unit, result.Unit);
    }

    private static byte[] Parse(string data) => Convert.FromHexString(data.Replace(" ", string.Empty));

    #endregion
}