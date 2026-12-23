using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class Pids20To3FTests
{
    #region Methods

    [TestMethod]
    public void Reads_supported_pids()
    {
        Assert.AreEqual(0x20, Pids.SupportedPids21To40.Id);
        CollectionAssert.AreEqual(new byte[] { 0x21, 0x2F, 0x33, 0x40 }, Pids.SupportedPids21To40.Decode([0x80, 0x02, 0x20, 0x01]).ToArray());
    }

    [TestMethod]
    public void Reads_distances()
    {
        Check(Pids.DistanceTraveledWithMilOn, 0x21);
        Check(Pids.DistanceTraveledSinceCodesCleared, 0x31);

        static void Check(Pid<Distance> pid, byte id)
            => PidAssert.HasRange(pid, id,
                                  ("0000", Distance.FromKilometers(0)),
                                  ("03E8", Distance.FromKilometers(1000)),
                                  ("FFFF", Distance.FromKilometers(65535)));
    }

    [TestMethod]
    public void Reads_fuel_rail_pressures()
    {
        PidAssert.HasRange(Pids.FuelRailPressure, 0x22,
                           ("0000", Pressure.FromKilopascals(0)),
                           ("1388", Pressure.FromKilopascals(395)),
                           ("FFFF", Pressure.FromKilopascals(5177.265)));

        PidAssert.HasRange(Pids.FuelRailGaugePressure, 0x23,
                           ("0000", Pressure.FromKilopascals(0)),
                           ("07D0", Pressure.FromKilopascals(20000)),
                           ("FFFF", Pressure.FromKilopascals(655350)));
    }

    [TestMethod]
    public void Reads_wide_range_oxygen_sensor_voltages()
    {
        Pid<WideRangeOxygenSensorVoltage>[] pids =
        [
            Pids.OxygenSensor1WideRangeVoltage, Pids.OxygenSensor2WideRangeVoltage, Pids.OxygenSensor3WideRangeVoltage, Pids.OxygenSensor4WideRangeVoltage,
            Pids.OxygenSensor5WideRangeVoltage, Pids.OxygenSensor6WideRangeVoltage, Pids.OxygenSensor7WideRangeVoltage, Pids.OxygenSensor8WideRangeVoltage
        ];

        for (int i = 0; i < pids.Length; i++)
        {
            Assert.AreEqual($"Oxygen sensor {i + 1} wide-range voltage", pids[i].Name);

            PidAssert.Decodes(pids[i], (byte)(0x24 + i),
                              ("00000000", new(0, Voltage.FromVolts(0))),
                              ("80008000", new(1, Voltage.FromVolts(4))),
                              ("60002000", new(0.75, Voltage.FromVolts(1))),
                              ("FFFFFFFF", new(1.999969482421875, Voltage.FromVolts(7.9998779296875))));
        }
    }

    [TestMethod]
    public void Reads_percentages()
    {
        Check(Pids.CommandedEgr, 0x2C);
        Check(Pids.CommandedEvaporativePurge, 0x2E);
        Check(Pids.FuelTankLevel, 0x2F);

        static void Check(Pid<Percentage> pid, byte id)
            => PidAssert.HasRange(pid, id,
                                  ("00", Percentage.FromPercent(0)),
                                  ("33", Percentage.FromPercent(20)),
                                  ("FF", Percentage.FromPercent(100)));
    }

    [TestMethod]
    public void Reads_egr_error()
        => PidAssert.HasRange(Pids.EgrError, 0x2D,
                              ("00", Percentage.FromPercent(-100)),
                              ("40", Percentage.FromPercent(-50)),
                              ("80", Percentage.FromPercent(0)),
                              ("FF", Percentage.FromPercent(99.21875)));

    [TestMethod]
    public void Reads_warm_ups()
        => PidAssert.HasRange(Pids.WarmUpsSinceCodesCleared, 0x30,
                              ("00", 0),
                              ("2A", 42),
                              ("FF", 255));

    [TestMethod]
    public void Reads_evaporative_system_vapor_pressure()
        => PidAssert.HasRange(Pids.EvaporativeSystemVaporPressure, 0x32,
                              ("8000", Pressure.FromPascals(-8192)),
                              ("FFFF", Pressure.FromPascals(-0.25)),
                              ("0000", Pressure.FromPascals(0)),
                              ("0190", Pressure.FromPascals(100)),
                              ("7FFF", Pressure.FromPascals(8191.75)));

    [TestMethod]
    public void Reads_barometric_pressure()
        => PidAssert.HasRange(Pids.AbsoluteBarometricPressure, 0x33,
                              ("00", Pressure.FromKilopascals(0)),
                              ("65", Pressure.FromKilopascals(101)),
                              ("FF", Pressure.FromKilopascals(255)));

    [TestMethod]
    public void Reads_wide_range_oxygen_sensor_currents()
    {
        Pid<WideRangeOxygenSensorCurrent>[] pids =
        [
            Pids.OxygenSensor1WideRangeCurrent, Pids.OxygenSensor2WideRangeCurrent, Pids.OxygenSensor3WideRangeCurrent, Pids.OxygenSensor4WideRangeCurrent,
            Pids.OxygenSensor5WideRangeCurrent, Pids.OxygenSensor6WideRangeCurrent, Pids.OxygenSensor7WideRangeCurrent, Pids.OxygenSensor8WideRangeCurrent
        ];

        for (int i = 0; i < pids.Length; i++)
        {
            Assert.AreEqual($"Oxygen sensor {i + 1} wide-range current", pids[i].Name);

            PidAssert.Decodes(pids[i], (byte)(0x34 + i),
                              ("00000000", new(0, Current.FromMilliamperes(-128))),
                              ("60007F80", new(0.75, Current.FromMilliamperes(-0.5))),
                              ("80008000", new(1, Current.FromMilliamperes(0))),
                              ("FFFFFFFF", new(1.999969482421875, Current.FromMilliamperes(127.99609375))));
        }
    }

    [TestMethod]
    public void Reads_catalyst_temperatures()
    {
        Check(Pids.CatalystTemperatureBank1Sensor1, 0x3C);
        Check(Pids.CatalystTemperatureBank2Sensor1, 0x3D);
        Check(Pids.CatalystTemperatureBank1Sensor2, 0x3E);
        Check(Pids.CatalystTemperatureBank2Sensor2, 0x3F);

        static void Check(Pid<Temperature> pid, byte id)
            => PidAssert.HasRange(pid, id,
                                  ("0000", Temperature.FromCelsius(-40)),
                                  ("0190", Temperature.FromCelsius(0)),
                                  ("11E4", Temperature.FromCelsius(418)),
                                  ("FFFF", Temperature.FromCelsius(6513.5)));
    }

    #endregion
}