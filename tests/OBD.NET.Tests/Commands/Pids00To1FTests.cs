using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class Pids00To1FTests
{
    #region Methods

    [TestMethod]
    public void Reads_supported_pids()
    {
        Assert.AreEqual(0x00, Pids.SupportedPids01To20.Id);
        Assert.AreEqual(4, Pids.SupportedPids01To20.Length);

        AssertSupportedPids("00000000", "");
        AssertSupportedPids("80000001", "01 20");
        AssertSupportedPids("BE1FA813", "01 03 04 05 06 07 0C 0D 0E 0F 10 11 13 15 1C 1F 20");
        AssertSupportedPids("FFFFFFFF", "01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F 10 11 12 13 14 15 16 17 18 19 1A 1B 1C 1D 1E 1F 20");
    }

    private static void AssertSupportedPids(string data, string expected)
        => Assert.AreEqual(expected.Replace(" ", ""), Convert.ToHexString([.. Pids.SupportedPids01To20.Decode(Convert.FromHexString(data))]));

    [TestMethod]
    public void Reads_fuel_system_status()
        => PidAssert.Decodes(Pids.FuelSystemStatus, 0x03,
                             ("0000", new(FuelSystemState.Inactive, FuelSystemState.Inactive)),
                             ("0100", new(FuelSystemState.OpenLoopEngineCold, FuelSystemState.Inactive)),
                             ("0204", new(FuelSystemState.ClosedLoop, FuelSystemState.OpenLoopLoadOrDeceleration)),
                             ("0810", new(FuelSystemState.OpenLoopSystemFailure, FuelSystemState.ClosedLoopWithFault)));

    [TestMethod]
    public void Reads_percentages()
    {
        Check(Pids.CalculatedEngineLoad, 0x04);
        Check(Pids.ThrottlePosition, 0x11);

        static void Check(Pid<Percentage> pid, byte id)
            => PidAssert.HasRange(pid, id,
                                  ("00", Percentage.FromPercent(0)),
                                  ("33", Percentage.FromPercent(20)),
                                  ("FF", Percentage.FromPercent(100)));
    }

    [TestMethod]
    public void Reads_temperatures()
    {
        Check(Pids.EngineCoolantTemperature, 0x05);
        Check(Pids.IntakeAirTemperature, 0x0F);

        static void Check(Pid<Temperature> pid, byte id)
            => PidAssert.HasRange(pid, id,
                                  ("00", Temperature.FromCelsius(-40)),
                                  ("28", Temperature.FromCelsius(0)),
                                  ("7B", Temperature.FromCelsius(83)),
                                  ("FF", Temperature.FromCelsius(215)));
    }

    [TestMethod]
    public void Reads_fuel_trims()
    {
        Check(Pids.ShortTermFuelTrimBank1, 0x06);
        Check(Pids.LongTermFuelTrimBank1, 0x07);
        Check(Pids.ShortTermFuelTrimBank2, 0x08);
        Check(Pids.LongTermFuelTrimBank2, 0x09);

        static void Check(Pid<Percentage> pid, byte id)
            => PidAssert.HasRange(pid, id,
                                  ("00", Percentage.FromPercent(-100)),
                                  ("40", Percentage.FromPercent(-50)),
                                  ("80", Percentage.FromPercent(0)),
                                  ("FF", Percentage.FromPercent(99.21875)));
    }

    [TestMethod]
    public void Reads_pressures()
    {
        PidAssert.HasRange(Pids.FuelPressure, 0x0A,
                           ("00", Pressure.FromKilopascals(0)),
                           ("64", Pressure.FromKilopascals(300)),
                           ("FF", Pressure.FromKilopascals(765)));

        PidAssert.HasRange(Pids.IntakeManifoldAbsolutePressure, 0x0B,
                           ("00", Pressure.FromKilopascals(0)),
                           ("65", Pressure.FromKilopascals(101)),
                           ("FF", Pressure.FromKilopascals(255)));
    }

    [TestMethod]
    public void Reads_engine_speed()
        => PidAssert.HasRange(Pids.EngineSpeed, 0x0C,
                              ("0000", RotationalSpeed.FromRevolutionsPerMinute(0)),
                              ("1AF8", RotationalSpeed.FromRevolutionsPerMinute(1726)),
                              ("FFFF", RotationalSpeed.FromRevolutionsPerMinute(16383.75)));

    [TestMethod]
    public void Reads_vehicle_speed()
        => PidAssert.HasRange(Pids.VehicleSpeed, 0x0D,
                              ("00", Speed.FromKilometersPerHour(0)),
                              ("58", Speed.FromKilometersPerHour(88)),
                              ("FF", Speed.FromKilometersPerHour(255)));

    [TestMethod]
    public void Reads_timing_advance()
        => PidAssert.HasRange(Pids.TimingAdvance, 0x0E,
                              ("00", Angle.FromDegrees(-64)),
                              ("80", Angle.FromDegrees(0)),
                              ("99", Angle.FromDegrees(12.5)),
                              ("FF", Angle.FromDegrees(63.5)));

    [TestMethod]
    public void Reads_mass_air_flow()
        => PidAssert.HasRange(Pids.MassAirFlow, 0x10,
                              ("0000", MassFlow.FromGramsPerSecond(0)),
                              ("0190", MassFlow.FromGramsPerSecond(4)),
                              ("FFFF", MassFlow.FromGramsPerSecond(655.35)));

    [TestMethod]
    public void Reads_secondary_air_status()
        => PidAssert.Decodes(Pids.CommandedSecondaryAirStatus, 0x12,
                             ("00", SecondaryAirStatus.Unknown),
                             ("01", SecondaryAirStatus.Upstream),
                             ("02", SecondaryAirStatus.Downstream),
                             ("04", SecondaryAirStatus.AtmosphereOrOff),
                             ("08", SecondaryAirStatus.OnForDiagnostics));

    [TestMethod]
    public void Reads_present_oxygen_sensors()
    {
        PidAssert.Decodes(Pids.OxygenSensorsPresent2Banks, 0x13,
                          ("00", OxygenSensors.None),
                          ("01", OxygenSensors.Bank1Sensor1),
                          ("02", OxygenSensors.Bank1Sensor2),
                          ("04", OxygenSensors.Bank1Sensor3),
                          ("08", OxygenSensors.Bank1Sensor4),
                          ("10", OxygenSensors.Bank2Sensor1),
                          ("20", OxygenSensors.Bank2Sensor2),
                          ("40", OxygenSensors.Bank2Sensor3),
                          ("80", OxygenSensors.Bank2Sensor4),
                          ("33", OxygenSensors.Bank1Sensor1 | OxygenSensors.Bank1Sensor2 | OxygenSensors.Bank2Sensor1 | OxygenSensors.Bank2Sensor2));

        PidAssert.Decodes(Pids.OxygenSensorsPresent4Banks, 0x1D,
                          ("00", OxygenSensors.None),
                          ("01", OxygenSensors.Bank1Sensor1),
                          ("02", OxygenSensors.Bank1Sensor2),
                          ("04", OxygenSensors.Bank2Sensor1),
                          ("08", OxygenSensors.Bank2Sensor2),
                          ("10", OxygenSensors.Bank3Sensor1),
                          ("20", OxygenSensors.Bank3Sensor2),
                          ("40", OxygenSensors.Bank4Sensor1),
                          ("80", OxygenSensors.Bank4Sensor2),
                          ("0F", OxygenSensors.Bank1Sensor1 | OxygenSensors.Bank1Sensor2 | OxygenSensors.Bank2Sensor1 | OxygenSensors.Bank2Sensor2));
    }

    [TestMethod]
    public void Reads_oxygen_sensor_voltages()
    {
        Pid<OxygenSensorVoltage>[] pids =
        [
            Pids.OxygenSensor1Voltage, Pids.OxygenSensor2Voltage, Pids.OxygenSensor3Voltage, Pids.OxygenSensor4Voltage,
            Pids.OxygenSensor5Voltage, Pids.OxygenSensor6Voltage, Pids.OxygenSensor7Voltage, Pids.OxygenSensor8Voltage
        ];

        for (int i = 0; i < pids.Length; i++)
        {
            Assert.AreEqual($"Oxygen sensor {i + 1} voltage", pids[i].Name);

            PidAssert.Decodes(pids[i], (byte)(0x14 + i),
                              ("0000", new(Voltage.FromVolts(0), Percentage.FromPercent(-100))),
                              ("5A80", new(Voltage.FromVolts(0.45), Percentage.FromPercent(0))),
                              ("FFFE", new(Voltage.FromVolts(1.275), Percentage.FromPercent(98.4375))),
                              ("5AFF", new(Voltage.FromVolts(0.45), null)));
        }
    }

    [TestMethod]
    public void Reads_obd_standard()
        => PidAssert.Decodes(Pids.ObdStandard, 0x1C,
                             ("01", ObdStandard.ObdII),
                             ("06", ObdStandard.Eobd),
                             ("23", ObdStandard.ObdBr3),
                             ("FA", (ObdStandard)250));

    [TestMethod]
    public void Reads_power_take_off()
        => PidAssert.Decodes(Pids.PowerTakeOffActive, 0x1E,
                             ("00", false),
                             ("01", true),
                             ("FE", false));

    [TestMethod]
    public void Reads_run_time()
        => PidAssert.HasRange(Pids.RunTimeSinceEngineStart, 0x1F,
                              ("0000", TimeSpan.Zero),
                              ("0E10", TimeSpan.FromHours(1)),
                              ("FFFF", new TimeSpan(18, 12, 15)));

    #endregion
}