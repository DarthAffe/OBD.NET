using System;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Values;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class VehicleInformationTests
{
    #region Constants

    private const string Vin = "1D4GP00R55B123456";

    #endregion

    #region Methods - Text

    [TestMethod]
    public void Reads_the_vin()
    {
        byte[] vin = Encoding.ASCII.GetBytes(Vin);

        Assert.AreEqual(Vin, VehicleInformation.Vin.Decode([0x01, .. vin]));
        Assert.AreEqual(Vin, VehicleInformation.Vin.Decode([0x00, 0x00, 0x00, .. vin]));

        // Older cars can have a shorter number.
        Assert.AreEqual("ABC123", VehicleInformation.Vin.Decode([0x01, .. new byte[11], .. "ABC123"u8]));

        // The ECU was never programmed.
        Assert.AreEqual(string.Empty, VehicleInformation.Vin.Decode([0x01, .. new byte[17]]));
        Assert.AreEqual(string.Empty, VehicleInformation.Vin.Decode([0x01, .. Enumerable.Repeat((byte)0xFF, 17)]));
        Assert.AreEqual(string.Empty, VehicleInformation.Vin.Decode([0x01, .. Enumerable.Repeat((byte)' ', 17)]));
    }

    [TestMethod]
    public void Reads_calibration_ids()
    {
        byte[] first = [.. "56028949AC"u8, .. new byte[6]];
        byte[] second = [.. "JMB*36761500 "u8, .. new byte[3]];

        Assert.AreEqual("56028949AC", string.Join('|', VehicleInformation.CalibrationIds.Decode([0x01, .. first])));
        Assert.AreEqual("56028949AC|JMB*36761500", string.Join('|', VehicleInformation.CalibrationIds.Decode([0x02, .. first, .. second])));
        Assert.AreEqual("56028949AC|JMB*36761500", string.Join('|', VehicleInformation.CalibrationIds.Decode([.. first, .. second])));

        // An empty one stays, because the checksums have the same order.
        Assert.AreEqual("|56028949AC", string.Join('|', VehicleInformation.CalibrationIds.Decode([0x02, .. new byte[16], .. first])));
    }

    [TestMethod]
    public void Reads_the_ecu_name()
    {
        byte[] name = [.. "ECM"u8, 0x00, .. "-EngineControl"u8, 0x00, 0x00];

        Assert.AreEqual("ECM-EngineControl", VehicleInformation.EcuName.Decode([0x01, .. name]));
        Assert.AreEqual("ECM-EngineControl", VehicleInformation.EcuName.Decode(name));

        // Nothing that could confuse a console or a file.
        Assert.AreEqual("A?B?C?", VehicleInformation.EcuName.Decode([0x01, .. "A\u001BB\nC"u8, 0x80, .. new byte[14]]));
    }

    #endregion

    #region Methods - Numbers

    [TestMethod]
    public void Reads_calibration_verification_numbers()
    {
        Assert.AreEqual("1791BC82", string.Join('|', VehicleInformation.CalibrationVerificationNumbers.Decode([0x01, 0x17, 0x91, 0xBC, 0x82]).Select(x => $"{x:X8}")));
        Assert.AreEqual("1791BC82|00000012", string.Join('|', VehicleInformation.CalibrationVerificationNumbers.Decode([0x02, 0x17, 0x91, 0xBC, 0x82, 0x00, 0x00, 0x00, 0x12]).Select(x => $"{x:X8}")));
        Assert.AreEqual("1791BC82|00000012", string.Join('|', VehicleInformation.CalibrationVerificationNumbers.Decode([0x17, 0x91, 0xBC, 0x82, 0x00, 0x00, 0x00, 0x12]).Select(x => $"{x:X8}")));
    }

    [TestMethod]
    public void Reads_the_in_use_performance_of_gasoline_engines()
    {
        const string All = "CatalystBank1=258/259 CatalystBank2=260/261 OxygenSensorBank1=262/263 OxygenSensorBank2=264/265 Egr=266/267 SecondaryAirSystem=268/269 EvaporativeSystem=270/271 "
                         + "SecondaryOxygenSensorBank1=272/273 SecondaryOxygenSensorBank2=274/275";

        Check(VehicleInformation.GasolineInUsePerformance, 20, All);
        Check(VehicleInformation.GasolineInUsePerformance, 16, All[..All.IndexOf(" SecondaryOxygenSensorBank1", StringComparison.Ordinal)]);

        // Newer cars can have more counters.
        Check(VehicleInformation.GasolineInUsePerformance, 28, All);
        Check(VehicleInformation.GasolineInUsePerformance, 2, string.Empty);
    }

    [TestMethod]
    public void Reads_the_in_use_performance_of_diesel_engines()
    {
        const string All = "NmhcCatalyst=258/259 NoxCatalyst=260/261 NoxAdsorber=262/263 DieselParticulateFilter=264/265 ExhaustGasSensor=266/267 Egr=268/269 BoostPressure=270/271 FuelSystem=272/273";

        Check(VehicleInformation.DieselInUsePerformance, 18, All);
        Check(VehicleInformation.DieselInUsePerformance, 16, All[..All.IndexOf(" FuelSystem", StringComparison.Ordinal)]);
    }

    [TestMethod]
    public void Calculates_the_ratio()
    {
        Assert.AreEqual(0.75, new MonitorPerformance(PerformanceMonitor.Egr, 3, 4).Ratio);
        Assert.AreEqual(2.0, new MonitorPerformance(PerformanceMonitor.Egr, 4, 2).Ratio);
        Assert.AreEqual(0.0, new MonitorPerformance(PerformanceMonitor.Egr, 0, 2).Ratio);
        Assert.IsNull(new MonitorPerformance(PerformanceMonitor.Egr, 0, 0).Ratio);
    }

    #endregion

    #region Methods - Problems

    // With the older protocols the last messages of four bytes can be missing without anyone noticing it before.
    [TestMethod]
    public void Refuses_a_wrong_length_or_number()
    {
        foreach (int length in Enumerable.Range(0, 40).Except([17, 18, 20]))
            AssertFails(VehicleInformation.Vin, CreateData(length, 1));

        foreach (int length in Enumerable.Range(0, 40).Except([16, 17, 32]))
            AssertFails(VehicleInformation.CalibrationIds, CreateData(length, 1));

        foreach (int length in Enumerable.Range(0, 40).Except([20, 21]))
            AssertFails(VehicleInformation.EcuName, CreateData(length, 1));

        foreach (int length in new[] { 0, 1, 2, 3, 6, 7, 9, 10, 11, 13 })
            AssertFails(VehicleInformation.CalibrationVerificationNumbers, CreateData(length, 1));

        foreach (int length in new[] { 0, 1, 2, 3, 6, 7, 33, 34, 35, 37 })
        {
            AssertFails(VehicleInformation.GasolineInUsePerformance, CreateData(length, 17));
            AssertFails(VehicleInformation.DieselInUsePerformance, CreateData(length, 17));
        }

        AssertFails(VehicleInformation.Vin, CreateData(18, 2));
        AssertFails(VehicleInformation.EcuName, CreateData(21, 0));

        // There can only be one.
        AssertFails(VehicleInformation.Vin, CreateData(35, 2));
        AssertFails(VehicleInformation.EcuName, CreateData(40, 0));
        AssertFails(VehicleInformation.EcuName, CreateData(41, 2));
    }

    #endregion

    #region Methods - Helpers

    // Every counter has a different value: 0x100, 0x101 and so on.
    private static void Check(ObdCommand<InUsePerformance> command, int count, string expected)
    {
        byte[] counters = [.. Enumerable.Range(0, count).SelectMany(x => new byte[] { 0x01, (byte)x })];
        foreach (byte[] data in new[] { counters, [(byte)count, .. counters] })
        {
            InUsePerformance value = command.Decode(data);
            Assert.AreEqual(0x100, value.ConditionsCount);
            Assert.AreEqual(0x101, value.IgnitionCount);
            Assert.AreEqual(expected, string.Join(' ', value.Monitors.Select(x => $"{x.Monitor}={x.CompletionCount}/{x.ConditionsCount}")));
        }
    }

    private static byte[] CreateData(int length, byte first)
    {
        byte[] data = new byte[length];
        if (length > 0)
            data[0] = first;

        return data;
    }

    private static void AssertFails<T>(ObdCommand<T> command, byte[] data) => Assert.ThrowsExactly<ArgumentException>(() => command.Decode(data), $"{command.Name} with {data.Length} bytes");

    #endregion
}