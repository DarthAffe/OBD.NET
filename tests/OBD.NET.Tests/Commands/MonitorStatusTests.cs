using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Values;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class MonitorStatusTests
{
    #region Constants

    private const ReadinessTests CommonTests = ReadinessTests.Misfire | ReadinessTests.FuelSystem | ReadinessTests.Components;

    private const ReadinessTests GasolineTests = CommonTests | ReadinessTests.Egr | ReadinessTests.Catalyst | ReadinessTests.HeatedCatalyst | ReadinessTests.EvaporativeSystem
                                               | ReadinessTests.SecondaryAirSystem | ReadinessTests.GasolineParticulateFilter | ReadinessTests.OxygenSensor | ReadinessTests.OxygenSensorHeater;

    private const ReadinessTests DieselTests = CommonTests | ReadinessTests.Egr | ReadinessTests.NmhcCatalyst | ReadinessTests.NoxAftertreatment
                                             | ReadinessTests.BoostPressure | ReadinessTests.ExhaustGasSensor | ReadinessTests.DieselParticulateFilter;

    #endregion

    #region Methods

    // 81076504 is the example of the ELM327 datasheet.
    [TestMethod]
    public void Reads_the_status_since_the_codes_were_cleared()
        => PidAssert.Decodes(Pids.MonitorStatus, 0x01,
                             ("00000000", new(false, 0, false, ReadinessTests.None, ReadinessTests.None)),
                             ("81076504", new(true, 1, false, CommonTests | ReadinessTests.Catalyst | ReadinessTests.EvaporativeSystem | ReadinessTests.OxygenSensor | ReadinessTests.OxygenSensorHeater, ReadinessTests.EvaporativeSystem)),
                             ("7F000000", new(false, 127, false, ReadinessTests.None, ReadinessTests.None)),
                             ("80000000", new(true, 0, false, ReadinessTests.None, ReadinessTests.None)),
                             ("0077FFFF", new(false, 0, false, GasolineTests, GasolineTests)),
                             ("007FFFFF", new(false, 0, true, DieselTests, DieselTests)),
                             ("0007FF00", new(false, 0, false, GasolineTests, ReadinessTests.None)),
                             ("000FFF00", new(false, 0, true, DieselTests, ReadinessTests.None)));

    [TestMethod]
    public void Leaves_out_incomplete_tests_that_are_not_supported()
        => PidAssert.Decodes(Pids.MonitorStatus, 0x01,
                             ("007000FF", new(false, 0, false, ReadinessTests.None, ReadinessTests.None)),
                             ("007101FF", new(false, 0, false, ReadinessTests.Misfire | ReadinessTests.Catalyst, ReadinessTests.Misfire | ReadinessTests.Catalyst)),
                             ("007A02FF", new(false, 0, true, ReadinessTests.FuelSystem | ReadinessTests.NoxAftertreatment, ReadinessTests.FuelSystem | ReadinessTests.NoxAftertreatment)));

    // The last two only contain reserved bits, apart from the kind of engine.
    [TestMethod]
    public void Reads_the_status_of_the_drive_cycle()
        => PidAssert.Decodes(Pids.MonitorStatusThisDriveCycle, 0x41,
                             ("00000000", new(false, ReadinessTests.None, ReadinessTests.None)),
                             ("0007FF00", new(false, GasolineTests, ReadinessTests.None)),
                             ("000FFF00", new(true, DieselTests, ReadinessTests.None)),
                             ("FF800000", new(false, ReadinessTests.None, ReadinessTests.None)),
                             ("00081414", new(true, ReadinessTests.None, ReadinessTests.None)));

    [TestMethod]
    public void Keeps_incomplete_tests_that_are_not_enabled()
        => PidAssert.Decodes(Pids.MonitorStatusThisDriveCycle, 0x41,
                             ("007000FF", new(false, ReadinessTests.None, GasolineTests)),
                             ("007800FF", new(true, ReadinessTests.None, DieselTests)),
                             ("00250104", new(false, ReadinessTests.Misfire | ReadinessTests.Components | ReadinessTests.Catalyst, ReadinessTests.FuelSystem | ReadinessTests.EvaporativeSystem)));

    [TestMethod]
    [DataRow(false, 0, ReadinessTests.Catalyst)]
    [DataRow(false, 1, ReadinessTests.HeatedCatalyst)]
    [DataRow(false, 2, ReadinessTests.EvaporativeSystem)]
    [DataRow(false, 3, ReadinessTests.SecondaryAirSystem)]
    [DataRow(false, 4, ReadinessTests.GasolineParticulateFilter)]
    [DataRow(false, 5, ReadinessTests.OxygenSensor)]
    [DataRow(false, 6, ReadinessTests.OxygenSensorHeater)]
    [DataRow(false, 7, ReadinessTests.Egr)]
    [DataRow(true, 0, ReadinessTests.NmhcCatalyst)]
    [DataRow(true, 1, ReadinessTests.NoxAftertreatment)]
    [DataRow(true, 2, ReadinessTests.None)]
    [DataRow(true, 3, ReadinessTests.BoostPressure)]
    [DataRow(true, 4, ReadinessTests.None)]
    [DataRow(true, 5, ReadinessTests.ExhaustGasSensor)]
    [DataRow(true, 6, ReadinessTests.DieselParticulateFilter)]
    [DataRow(true, 7, ReadinessTests.Egr)]
    public void Reads_tests_that_depend_on_the_engine(bool isDiesel, int bit, ReadinessTests expected)
        => AssertTest(isDiesel, 0x00, (byte)(1 << bit), expected);

    [TestMethod]
    [DataRow(0, ReadinessTests.Misfire)]
    [DataRow(1, ReadinessTests.FuelSystem)]
    [DataRow(2, ReadinessTests.Components)]
    public void Reads_common_tests(int bit, ReadinessTests expected)
    {
        AssertTest(false, (byte)(1 << bit), 0x00, expected);
        AssertTest(true, (byte)(1 << bit), 0x00, expected);
    }

    [TestMethod]
    public void Has_a_separate_flag_for_every_test()
    {
        int[] values = [.. Enum.GetValues<ReadinessTests>().Select(test => (int)test)];

        Assert.AreEqual((1 << (values.Length - 1)) - 1, values.Sum());
        Assert.AreEqual(GasolineTests | DieselTests, (ReadinessTests)values.Sum());
    }

    private static void AssertTest(bool isDiesel, byte common, byte specific, ReadinessTests expected)
    {
        byte engine = (byte)(isDiesel ? 0x08 : 0x00);
        byte[] complete = [0x00, (byte)(engine | common), specific, 0x00];
        byte[] incomplete = [0x00, (byte)(engine | common | (common << 4)), specific, specific];

        Assert.AreEqual(new MonitorStatus(false, 0, isDiesel, expected, ReadinessTests.None), Pids.MonitorStatus.Decode(complete));
        Assert.AreEqual(new MonitorStatus(false, 0, isDiesel, expected, expected), Pids.MonitorStatus.Decode(incomplete));
        Assert.AreEqual(new DriveCycleMonitorStatus(isDiesel, expected, ReadinessTests.None), Pids.MonitorStatusThisDriveCycle.Decode(complete));
        Assert.AreEqual(new DriveCycleMonitorStatus(isDiesel, expected, expected), Pids.MonitorStatusThisDriveCycle.Decode(incomplete));
    }

    #endregion
}