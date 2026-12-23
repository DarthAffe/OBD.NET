using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class Pids40To5FTests
{
    #region Methods

    [TestMethod]
    public void Reads_supported_pids()
    {
        Assert.AreEqual(0x40, Pids.SupportedPids41To60.Id);
        CollectionAssert.AreEqual(new byte[] { 0x41, 0x4F, 0x53, 0x60 }, Pids.SupportedPids41To60.Decode([0x80, 0x02, 0x20, 0x01]).ToArray());
    }

    [TestMethod]
    public void Reads_control_module_voltage()
        => PidAssert.HasRange(Pids.ControlModuleVoltage, 0x42,
                              ("0000", Voltage.FromVolts(0)),
                              ("36B0", Voltage.FromVolts(14)),
                              ("FFFF", Voltage.FromVolts(65.535)));

    [TestMethod]
    public void Reads_absolute_engine_load()
        => PidAssert.HasRange(Pids.AbsoluteEngineLoad, 0x43,
                              ("0000", Percentage.FromPercent(0)),
                              ("00FF", Percentage.FromPercent(100)),
                              ("0198", Percentage.FromPercent(160)),
                              ("FFFF", Percentage.FromPercent(25700)));

    [TestMethod]
    public void Reads_commanded_lambda()
        => PidAssert.HasRange(Pids.CommandedLambda, 0x44,
                              ("0000", 0),
                              ("6000", 0.75),
                              ("8000", 1),
                              ("FFFF", 1.999969482421875));

    [TestMethod]
    public void Reads_percentages()
    {
        Check(Pids.RelativeThrottlePosition, 0x45);
        Check(Pids.ThrottlePositionB, 0x47);
        Check(Pids.ThrottlePositionC, 0x48);
        Check(Pids.AcceleratorPedalPositionD, 0x49);
        Check(Pids.AcceleratorPedalPositionE, 0x4A);
        Check(Pids.AcceleratorPedalPositionF, 0x4B);
        Check(Pids.CommandedThrottleActuator, 0x4C);
        Check(Pids.AlcoholFuelPercentage, 0x52);
        Check(Pids.RelativeAcceleratorPedalPosition, 0x5A);
        Check(Pids.HybridBatteryRemainingCharge, 0x5B);

        static void Check(Pid<Percentage> pid, byte id)
            => PidAssert.HasRange(pid, id,
                                  ("00", Percentage.FromPercent(0)),
                                  ("33", Percentage.FromPercent(20)),
                                  ("FF", Percentage.FromPercent(100)));
    }

    [TestMethod]
    public void Reads_temperatures()
    {
        Check(Pids.AmbientAirTemperature, 0x46);
        Check(Pids.EngineOilTemperature, 0x5C);

        static void Check(Pid<Temperature> pid, byte id)
            => PidAssert.HasRange(pid, id,
                                  ("00", Temperature.FromCelsius(-40)),
                                  ("28", Temperature.FromCelsius(0)),
                                  ("87", Temperature.FromCelsius(95)),
                                  ("FF", Temperature.FromCelsius(215)));
    }

    [TestMethod]
    public void Reads_run_times()
    {
        Check(Pids.RunTimeWithMilOn, 0x4D);
        Check(Pids.RunTimeSinceCodesCleared, 0x4E);

        static void Check(Pid<TimeSpan> pid, byte id)
            => PidAssert.HasRange(pid, id,
                                  ("0000", TimeSpan.Zero),
                                  ("005A", new TimeSpan(1, 30, 0)),
                                  ("FFFF", new TimeSpan(45, 12, 15, 0)));
    }

    [TestMethod]
    public void Reads_sensor_maximums()
        => PidAssert.Decodes(Pids.SensorMaximums, 0x4F,
                             ("00000000", new(null, null, null, null)),
                             ("00000028", new(null, null, null, Pressure.FromKilopascals(400))),
                             ("04108000", new(4, Voltage.FromVolts(16), Current.FromMilliamperes(128), null)),
                             ("FFFFFFFF", new(255, Voltage.FromVolts(255), Current.FromMilliamperes(255), Pressure.FromKilopascals(2550))));

    [TestMethod]
    public void Reads_mass_air_flow_maximum()
        => PidAssert.Decodes(Pids.MassAirFlowMaximum, 0x50,
                             ("00000000", null),
                             ("00FFFFFF", null),
                             ("50000000", MassFlow.FromGramsPerSecond(800)),
                             ("FF000000", MassFlow.FromGramsPerSecond(2550)));

    [TestMethod]
    public void Reads_fuel_type()
        => PidAssert.Decodes(Pids.FuelType, 0x51,
                             ("00", FuelType.NotAvailable),
                             ("01", FuelType.Gasoline),
                             ("04", FuelType.Diesel),
                             ("08", FuelType.Electric),
                             ("11", FuelType.HybridGasoline),
                             ("17", FuelType.BifuelDiesel),
                             ("FF", (FuelType)255));

    [TestMethod]
    public void Reads_evaporative_system_vapor_pressures()
    {
        PidAssert.HasRange(Pids.EvaporativeSystemAbsoluteVaporPressure, 0x53,
                           ("0000", Pressure.FromKilopascals(0)),
                           ("4E20", Pressure.FromKilopascals(100)),
                           ("FFFF", Pressure.FromKilopascals(327.675)));

        PidAssert.HasRange(Pids.EvaporativeSystemWideRangeVaporPressure, 0x54,
                           ("8000", Pressure.FromPascals(-32768)),
                           ("FFFF", Pressure.FromPascals(-1)),
                           ("0000", Pressure.FromPascals(0)),
                           ("03E8", Pressure.FromPascals(1000)),
                           ("7FFF", Pressure.FromPascals(32767)));
    }

    [TestMethod]
    public void Reads_secondary_fuel_trims_of_banks_1_and_3()
    {
        Check(Pids.ShortTermSecondaryFuelTrimBanks1And3, 0x55);
        Check(Pids.LongTermSecondaryFuelTrimBanks1And3, 0x56);

        static void Check(Pid<FuelTrimBanks1And3> pid, byte id)
        {
            Assert.AreEqual(id, pid.Id);
            Assert.IsNull(pid.Length);
            Assert.AreEqual(new(Percentage.FromPercent(-100), Percentage.FromPercent(99.21875)), pid.Decode([0x00, 0xFF]));
            Assert.AreEqual(new(Percentage.FromPercent(-50), Percentage.FromPercent(0)), pid.Decode([0x40, 0x80]));
            Assert.AreEqual(new(Percentage.FromPercent(25), null), pid.Decode([0xA0]));
        }
    }

    [TestMethod]
    public void Reads_secondary_fuel_trims_of_banks_2_and_4()
    {
        Check(Pids.ShortTermSecondaryFuelTrimBanks2And4, 0x57);
        Check(Pids.LongTermSecondaryFuelTrimBanks2And4, 0x58);

        static void Check(Pid<FuelTrimBanks2And4> pid, byte id)
        {
            Assert.AreEqual(id, pid.Id);
            Assert.IsNull(pid.Length);
            Assert.AreEqual(new(Percentage.FromPercent(-100), Percentage.FromPercent(99.21875)), pid.Decode([0x00, 0xFF]));
            Assert.AreEqual(new(Percentage.FromPercent(-50), Percentage.FromPercent(0)), pid.Decode([0x40, 0x80]));
            Assert.AreEqual(new(Percentage.FromPercent(25), null), pid.Decode([0xA0]));
        }
    }

    [TestMethod]
    public void Reads_fuel_rail_absolute_pressure()
        => PidAssert.HasRange(Pids.FuelRailAbsolutePressure, 0x59,
                              ("0000", Pressure.FromKilopascals(0)),
                              ("07D0", Pressure.FromKilopascals(20000)),
                              ("FFFF", Pressure.FromKilopascals(655350)));

    [TestMethod]
    public void Reads_fuel_injection_timing()
        => PidAssert.HasRange(Pids.FuelInjectionTiming, 0x5D,
                              ("0000", Angle.FromDegrees(-210)),
                              ("6900", Angle.FromDegrees(0)),
                              ("6E40", Angle.FromDegrees(10.5)),
                              ("FFFF", Angle.FromDegrees(301.9921875)));

    [TestMethod]
    public void Reads_engine_fuel_rate()
        => PidAssert.HasRange(Pids.EngineFuelRate, 0x5E,
                              ("0000", VolumeFlow.FromLitersPerHour(0)),
                              ("00AA", VolumeFlow.FromLitersPerHour(8.5)),
                              ("FFFF", VolumeFlow.FromLitersPerHour(3276.75)));

    [TestMethod]
    public void Reads_emission_requirements()
        => PidAssert.Decodes(Pids.EmissionRequirements, 0x5F,
                             ("0E", EmissionRequirements.EuroIV),
                             ("0F", EmissionRequirements.EuroV),
                             ("10", EmissionRequirements.EuroEev),
                             ("FF", (EmissionRequirements)255));

    #endregion
}