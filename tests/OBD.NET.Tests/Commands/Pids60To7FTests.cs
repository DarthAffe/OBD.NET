using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class Pids60To7FTests
{
    #region Methods

    [TestMethod]
    public void Reads_supported_pids()
    {
        Assert.AreEqual(0x60, Pids.SupportedPids61To80.Id);
        CollectionAssert.AreEqual(new byte[] { 0x61, 0x6F, 0x73, 0x80 }, Pids.SupportedPids61To80.Decode([0x80, 0x02, 0x20, 0x01]).ToArray());
    }

    [TestMethod]
    public void Reads_percent_torques()
    {
        Check(Pids.DriverDemandEnginePercentTorque, 0x61);
        Check(Pids.ActualEnginePercentTorque, 0x62);

        static void Check(Pid<Percentage> pid, byte id)
            => PidAssert.HasRange(pid, id,
                                  ("00", Percent(-125)),
                                  ("7D", Percent(0)),
                                  ("AF", Percent(50)),
                                  ("FF", Percent(130)));
    }

    [TestMethod]
    public void Reads_engine_reference_torque()
        => PidAssert.HasRange(Pids.EngineReferenceTorque, 0x63,
                              ("0000", Torque.FromNewtonMeters(0)),
                              ("0190", Torque.FromNewtonMeters(400)),
                              ("FFFF", Torque.FromNewtonMeters(65535)));

    [TestMethod]
    public void Reads_engine_percent_torque_points()
        => PidAssert.Decodes(Pids.EnginePercentTorquePoints, 0x64,
                             ("0000000000", new(Percent(-125), Percent(-125), Percent(-125), Percent(-125), Percent(-125))),
                             ("8796AFC8E1", new(Percent(10), Percent(25), Percent(50), Percent(75), Percent(100))),
                             ("FFFFFFFFFF", new(Percent(130), Percent(130), Percent(130), Percent(130), Percent(130))));

    [TestMethod]
    public void Reads_auxiliary_status()
        => PidAssert.Decodes(Pids.AuxiliaryStatus, 0x65,
                             ("00FF", new(null, null, null, null)),
                             ("0F00", new(false, false, false, false)),
                             ("0F0F", new(true, true, true, true)),
                             ("0101", new(true, null, null, null)),
                             ("0202", new(null, true, null, null)),
                             ("0404", new(null, null, true, null)),
                             ("0808", new(null, null, null, true)));

    [TestMethod]
    public void Reads_mass_air_flow_sensors()
        => PidAssert.Decodes(Pids.MassAirFlowSensors, 0x66,
                             ("00FFFFFFFF", new(null, null)),
                             ("0300000000", new(MassFlow.FromGramsPerSecond(0), MassFlow.FromGramsPerSecond(0))),
                             ("0101900000", new(MassFlow.FromGramsPerSecond(12.5), null)),
                             ("0200000190", new(null, MassFlow.FromGramsPerSecond(12.5))),
                             ("03FFFFFFFF", new(MassFlow.FromGramsPerSecond(2047.96875), MassFlow.FromGramsPerSecond(2047.96875))));

    [TestMethod]
    public void Reads_engine_coolant_temperature_sensors()
        => PidAssert.Decodes(Pids.EngineCoolantTemperatureSensors, 0x67,
                             ("00FFFF", new(null, null)),
                             ("030000", new(Celsius(-40), Celsius(-40))),
                             ("018200", new(Celsius(90), null)),
                             ("020082", new(null, Celsius(90))),
                             ("03FFFF", new(Celsius(215), Celsius(215))));

    [TestMethod]
    public void Reads_intake_air_temperature_sensors()
        => PidAssert.Decodes(Pids.IntakeAirTemperatureSensors, 0x68,
                             ("00FFFFFFFFFFFF", new(null, null, null, null, null, null)),
                             ("3F000000000000", new(Celsius(-40), Celsius(-40), Celsius(-40), Celsius(-40), Celsius(-40), Celsius(-40))),
                             ("3F292A2B2C2D2E", new(Celsius(1), Celsius(2), Celsius(3), Celsius(4), Celsius(5), Celsius(6))),
                             ("07292A2B000000", new(Celsius(1), Celsius(2), Celsius(3), null, null, null)),
                             ("2A292A2B2C2D2E", new(null, Celsius(2), null, Celsius(4), null, Celsius(6))),
                             ("3FFFFFFFFFFFFF", new(Celsius(215), Celsius(215), Celsius(215), Celsius(215), Celsius(215), Celsius(215))));

    [TestMethod]
    public void Reads_egr_positions()
        => PidAssert.Decodes(Pids.EgrPositions, 0x69,
                             ("00FFFFFFFFFFFF", new(null, null, null, null, null, null)),
                             ("3F000000000000", new(Percent(0), Percent(0), Percent(-100), Percent(0), Percent(0), Percent(-100))),
                             ("3F333340CCCC80", new(Percent(20), Percent(20), Percent(-50), Percent(80), Percent(80), Percent(0))),
                             ("15336640CCCC80", new(Percent(20), null, Percent(-50), null, Percent(80), null)),
                             ("3FFFFFFFFFFFFF", new(Percent(100), Percent(100), Percent(99.21875), Percent(100), Percent(100), Percent(99.21875))));

    [TestMethod]
    public void Reads_actuator_positions()
    {
        Check(Pids.DieselIntakeAirFlowPositions, 0x6A);
        Check(Pids.ThrottlePositions, 0x6C);
        Check(Pids.WastegatePositions, 0x72);

        static void Check(Pid<ActuatorPositions> pid, byte id)
            => PidAssert.Decodes(pid, id,
                                 ("00FFFFFFFF", new(null, null, null, null)),
                                 ("0F00000000", new(Percent(0), Percent(0), Percent(0), Percent(0))),
                                 ("0F336699CC", new(Percent(20), Percent(40), Percent(60), Percent(80))),
                                 ("03336699CC", new(Percent(20), Percent(40), null, null)),
                                 ("0A336699CC", new(null, Percent(40), null, Percent(80))),
                                 ("0FFFFFFFFF", new(Percent(100), Percent(100), Percent(100), Percent(100))));
    }

    [TestMethod]
    public void Reads_egr_temperatures()
        => PidAssert.Decodes(Pids.EgrTemperatures, 0x6B,
                             ("00FFFFFFFF", new(null, null, null, null)),
                             ("0F00000000", new(Celsius(-40), Celsius(-40), Celsius(-40), Celsius(-40))),
                             ("0F292A2B2C", new(Celsius(1), Celsius(2), Celsius(3), Celsius(4))),
                             ("0A292A2B2C", new(null, Celsius(2), null, Celsius(4))),
                             ("0FFFFFFFFF", new(Celsius(215), Celsius(215), Celsius(215), Celsius(215))));

    [TestMethod]
    public void Reads_egr_temperatures_with_wide_range()
        => PidAssert.Decodes(Pids.EgrTemperatures, 0x6B,
                             ("F000000000", new(Celsius(-40), Celsius(-40), Celsius(-40), Celsius(-40))),
                             ("F00A0B0C0D", new(Celsius(0), Celsius(4), Celsius(8), Celsius(12))),
                             ("30550A0000", new(Celsius(300), Celsius(0), null, null)),
                             ("4255292A00", new(null, Celsius(1), Celsius(128), null)),
                             ("F0FFFFFFFF", new(Celsius(980), Celsius(980), Celsius(980), Celsius(980))));

    [TestMethod]
    public void Reads_fuel_pressure_control()
        => PidAssert.Decodes(Pids.FuelPressureControl, 0x6D,
                             ("00FFFFFFFFFFFFFFFFFFFF", new(null, null, null, null, null, null)),
                             ("3F00000000000000000000", new(Kilopascals(0), Kilopascals(0), Celsius(-40), Kilopascals(0), Kilopascals(0), Celsius(-40))),
                             ("3F07D007CE4603E803E950", new(Kilopascals(20000), Kilopascals(19980), Celsius(30), Kilopascals(10000), Kilopascals(10010), Celsius(40))),
                             ("0707D007CE460000000000", new(Kilopascals(20000), Kilopascals(19980), Celsius(30), null, null, null)),
                             ("2A07D007CE4603E803E950", new(null, Kilopascals(19980), null, Kilopascals(10000), null, Celsius(40))),
                             ("3FFFFFFFFFFFFFFFFFFFFF", new(Kilopascals(655350), Kilopascals(655350), Celsius(215), Kilopascals(655350), Kilopascals(655350), Celsius(215))));

    [TestMethod]
    public void Reads_injection_pressure_control()
        => PidAssert.Decodes(Pids.InjectionPressureControl, 0x6E,
                             ("00FFFFFFFFFFFFFFFF", new(null, null, null, null)),
                             ("0F0000000000000000", new(Kilopascals(0), Kilopascals(0), Kilopascals(0), Kilopascals(0))),
                             ("0F07D007CE03E803E9", new(Kilopascals(20000), Kilopascals(19980), Kilopascals(10000), Kilopascals(10010))),
                             ("0A07D007CE03E803E9", new(null, Kilopascals(19980), null, Kilopascals(10010))),
                             ("0FFFFFFFFFFFFFFFFF", new(Kilopascals(655350), Kilopascals(655350), Kilopascals(655350), Kilopascals(655350))));

    [TestMethod]
    public void Reads_compressor_inlet_pressures()
        => PidAssert.Decodes(Pids.CompressorInletPressures, 0x6F,
                             ("00FFFF", new(null, null)),
                             ("030000", new(Kilopascals(0), Kilopascals(0))),
                             ("016400", new(Kilopascals(100), null)),
                             ("020064", new(null, Kilopascals(100))),
                             ("03FFFF", new(Kilopascals(255), Kilopascals(255))),
                             ("040D00", new(Kilopascals(104), null)),
                             ("09640D", new(Kilopascals(100), Kilopascals(104))),
                             ("0CFFFF", new(Kilopascals(2040), Kilopascals(2040))));

    [TestMethod]
    public void Reads_boost_pressure_control()
        => PidAssert.Decodes(Pids.BoostPressureControl, 0x70,
                             ("00FFFFFFFFFFFFFFFFFF", new(null, null, null, null, null, null)),
                             ("3F000000000000000000", new(Kilopascals(0), Kilopascals(0), BoostControlStatus.Unknown, Kilopascals(0), Kilopascals(0), BoostControlStatus.Unknown)),
                             ("3F1900189019201C2009", new(Kilopascals(200), Kilopascals(196.5), BoostControlStatus.OpenLoop, Kilopascals(201), Kilopascals(225), BoostControlStatus.ClosedLoop)),
                             ("07190018900000000002", new(Kilopascals(200), Kilopascals(196.5), BoostControlStatus.ClosedLoop, null, null, null)),
                             ("2A190018901920192009", new(null, Kilopascals(196.5), null, Kilopascals(201), null, BoostControlStatus.ClosedLoop)),
                             ("15190018901920192009", new(Kilopascals(200), null, BoostControlStatus.OpenLoop, null, Kilopascals(201), null)),
                             ("3FFFFFFFFFFFFFFFFFFF", new(Kilopascals(2047.96875), Kilopascals(2047.96875), BoostControlStatus.Fault, Kilopascals(2047.96875), Kilopascals(2047.96875), BoostControlStatus.Fault)));

    [TestMethod]
    public void Reads_variable_geometry_turbo_control()
        => PidAssert.Decodes(Pids.VariableGeometryTurboControl, 0x71,
                             ("00FFFFFFFFFF", new(null, null, null, null, null, null)),
                             ("3F0000000000", new(Percent(0), Percent(0), BoostControlStatus.Unknown, Percent(0), Percent(0), BoostControlStatus.Unknown)),
                             ("3F336699CC06", new(Percent(20), Percent(40), BoostControlStatus.ClosedLoop, Percent(60), Percent(80), BoostControlStatus.OpenLoop)),
                             ("2A336699CC06", new(null, Percent(40), null, Percent(60), null, BoostControlStatus.OpenLoop)),
                             ("15336699CC06", new(Percent(20), null, BoostControlStatus.ClosedLoop, null, Percent(80), null)),
                             ("3FFFFFFFFFFF", new(Percent(100), Percent(100), BoostControlStatus.Fault, Percent(100), Percent(100), BoostControlStatus.Fault)));

    [TestMethod]
    public void Reads_exhaust_pressures()
        => PidAssert.Decodes(Pids.ExhaustPressures, 0x73,
                             ("00FFFFFFFF", new(null, null)),
                             ("0300000000", new(Kilopascals(0), Kilopascals(0))),
                             ("0127740000", new(Kilopascals(101), null)),
                             ("0200002774", new(null, Kilopascals(101))),
                             ("03FFFFFFFF", new(Kilopascals(655.35), Kilopascals(655.35))));

    [TestMethod]
    public void Reads_turbocharger_speeds()
        => PidAssert.Decodes(Pids.TurbochargerSpeeds, 0x74,
                             ("00FFFFFFFF", new(null, null)),
                             ("0300000000", new(RotationalSpeed.FromRevolutionsPerMinute(0), RotationalSpeed.FromRevolutionsPerMinute(0))),
                             ("012EE00000", new(RotationalSpeed.FromRevolutionsPerMinute(120000), null)),
                             ("0200002EE0", new(null, RotationalSpeed.FromRevolutionsPerMinute(120000))),
                             ("03FFFFFFFF", new(RotationalSpeed.FromRevolutionsPerMinute(655350), RotationalSpeed.FromRevolutionsPerMinute(655350))));

    [TestMethod]
    public void Reads_turbocharger_temperatures()
    {
        Check(Pids.TurbochargerATemperatures, 0x75);
        Check(Pids.TurbochargerBTemperatures, 0x76);

        static void Check(Pid<TurbochargerTemperatures> pid, byte id)
            => PidAssert.Decodes(pid, id,
                                 ("00FFFFFFFFFFFF", new(null, null, null, null)),
                                 ("0F000000000000", new(Celsius(-40), Celsius(-40), Celsius(-40), Celsius(-40))),
                                 ("0F41A020D01CE8", new(Celsius(25), Celsius(120), Celsius(800), Celsius(700))),
                                 ("0541A020D01CE8", new(Celsius(25), null, Celsius(800), null)),
                                 ("0A41A020D01CE8", new(null, Celsius(120), null, Celsius(700))),
                                 ("0FFFFFFFFFFFFF", new(Celsius(215), Celsius(215), Celsius(6513.5), Celsius(6513.5))));
    }

    [TestMethod]
    public void Reads_charge_air_cooler_temperatures()
        => PidAssert.Decodes(Pids.ChargeAirCoolerTemperatures, 0x77,
                             ("00FFFFFFFF", new(null, null, null, null)),
                             ("0F00000000", new(Celsius(-40), Celsius(-40), Celsius(-40), Celsius(-40))),
                             ("0F292A2B2C", new(Celsius(1), Celsius(2), Celsius(3), Celsius(4))),
                             ("05292A2B2C", new(Celsius(1), null, Celsius(3), null)),
                             ("0A292A2B2C", new(null, Celsius(2), null, Celsius(4))),
                             ("0FFFFFFFFF", new(Celsius(215), Celsius(215), Celsius(215), Celsius(215))));

    [TestMethod]
    public void Reads_exhaust_gas_temperatures()
    {
        Check(Pids.ExhaustGasTemperaturesBank1, 0x78);
        Check(Pids.ExhaustGasTemperaturesBank2, 0x79);

        static void Check(Pid<ExhaustGasTemperatures> pid, byte id)
            => PidAssert.Decodes(pid, id,
                                 ("00FFFFFFFFFFFFFFFF", new(null, null, null, null)),
                                 ("0F0000000000000000", new(Celsius(-40), Celsius(-40), Celsius(-40), Celsius(-40))),
                                 ("0F20D01CE819001518", new(Celsius(800), Celsius(700), Celsius(600), Celsius(500))),
                                 ("0520D01CE819001518", new(Celsius(800), null, Celsius(600), null)),
                                 ("0A20D01CE819001518", new(null, Celsius(700), null, Celsius(500))),
                                 ("0FFFFFFFFFFFFFFFFF", new(Celsius(6513.5), Celsius(6513.5), Celsius(6513.5), Celsius(6513.5))));
    }

    [TestMethod]
    public void Reads_particulate_filter_pressures()
    {
        Check(Pids.ParticulateFilterPressuresBank1, 0x7A);
        Check(Pids.ParticulateFilterPressuresBank2, 0x7B);

        static void Check(Pid<ParticulateFilterPressures> pid, byte id)
            => PidAssert.Decodes(pid, id,
                                 ("00FFFFFFFFFFFF", new(null, null, null)),
                                 ("07800000000000", new(Kilopascals(-327.68), Kilopascals(0), Kilopascals(0))),
                                 ("07FF9C27742904", new(Kilopascals(-1), Kilopascals(101), Kilopascals(105))),
                                 ("0501F429682774", new(Kilopascals(5), null, Kilopascals(101))),
                                 ("0201F429682774", new(null, Kilopascals(106), null)),
                                 ("077FFFFFFFFFFF", new(Kilopascals(327.67), Kilopascals(655.35), Kilopascals(655.35))));
    }

    [TestMethod]
    public void Reads_particulate_filter_temperatures()
        => PidAssert.Decodes(Pids.ParticulateFilterTemperatures, 0x7C,
                             ("00FFFFFFFFFFFFFFFF", new(null, null, null, null)),
                             ("0F0000000000000000", new(Celsius(-40), Celsius(-40), Celsius(-40), Celsius(-40))),
                             ("0F20D01CE819001518", new(Celsius(800), Celsius(700), Celsius(600), Celsius(500))),
                             ("0520D01CE819001518", new(Celsius(800), null, Celsius(600), null)),
                             ("0A20D01CE819001518", new(null, Celsius(700), null, Celsius(500))),
                             ("0FFFFFFFFFFFFFFFFF", new(Celsius(6513.5), Celsius(6513.5), Celsius(6513.5), Celsius(6513.5))));

    [TestMethod]
    public void Reads_not_to_exceed_status()
    {
        Check(Pids.NoxNotToExceedStatus, 0x7D);
        Check(Pids.ParticulateMatterNotToExceedStatus, 0x7E);

        static void Check(Pid<NotToExceedStatus> pid, byte id)
            => PidAssert.Decodes(pid, id,
                                 ("00", new(false, false, false, false)),
                                 ("01", new(true, false, false, false)),
                                 ("02", new(false, true, false, false)),
                                 ("04", new(false, false, true, false)),
                                 ("08", new(false, false, false, true)),
                                 ("0F", new(true, true, true, true)));
    }

    [TestMethod]
    public void Reads_engine_run_times()
        => PidAssert.Decodes(Pids.EngineRunTimes, 0x7F,
                             ("00FFFFFFFFFFFFFFFFFFFFFFFF", new(null, null, null)),
                             ("07000000000000000000000000", new(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero)),
                             ("070036EE8000057E4000000E10", new(TimeSpan.FromHours(1000), TimeSpan.FromHours(100), TimeSpan.FromHours(1))),
                             ("050036EE8000057E4000000E10", new(TimeSpan.FromHours(1000), null, TimeSpan.FromHours(1))),
                             ("020036EE8000057E4000000E10", new(null, TimeSpan.FromHours(100), null)),
                             ("07FFFFFFFFFFFFFFFFFFFFFFFF", new(TimeSpan.FromSeconds(4294967295), TimeSpan.FromSeconds(4294967295), TimeSpan.FromSeconds(4294967295))));

    private static Percentage Percent(double value) => Percentage.FromPercent(value);

    private static Temperature Celsius(double value) => Temperature.FromCelsius(value);

    private static Pressure Kilopascals(double value) => Pressure.FromKilopascals(value);

    #endregion
}