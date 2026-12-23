using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class Pids80To9FTests
{
    #region Methods

    [TestMethod]
    public void Reads_supported_pids()
    {
        Assert.AreEqual(0x80, Pids.SupportedPids81ToA0.Id);
        CollectionAssert.AreEqual(new byte[] { 0x81, 0x8D, 0x9D, 0xA0 }, Pids.SupportedPids81ToA0.Decode([0x80, 0x08, 0x00, 0x09]).ToArray());
    }

    [TestMethod]
    public void Reads_auxiliary_emission_control_run_times()
    {
        Check(Pids.AuxiliaryEmissionControlRunTimes1To5, 0x81, 1);
        Check(Pids.AuxiliaryEmissionControlRunTimes6To10, 0x82, 6);
        Check(Pids.AuxiliaryEmissionControlRunTimes11To15, 0x89, 11);
        Check(Pids.AuxiliaryEmissionControlRunTimes16To20, 0x8A, 16);

        static void Check(Pid<IReadOnlyList<AuxiliaryEmissionControlRunTime>> pid, byte id, int firstDevice)
        {
            Assert.AreEqual(id, pid.Id);
            Assert.AreEqual(41, pid.Length);

            // The timers have the values 1 to 10.
            byte[] data = new byte[41];
            for (int i = 0; i < 10; i++)
                data[4 + (i * 4)] = (byte)(i + 1);

            AuxiliaryEmissionControlRunTime[] runTimes = [.. Enumerable.Range(0, 5).Select(i => new AuxiliaryEmissionControlRunTime(firstDevice + i, TimeSpan.FromSeconds((i * 2) + 1), TimeSpan.FromSeconds((i * 2) + 2)))];

            Assert.IsEmpty(pid.Decode(data));

            data[0] = 0x1F;
            CollectionAssert.AreEqual(runTimes, pid.Decode(data).ToArray());

            data[0] = 0x12;
            CollectionAssert.AreEqual(new[] { runTimes[1], runTimes[4] }, pid.Decode(data).ToArray());

            Array.Fill<byte>(data, 0xFF);
            Assert.AreEqual(new AuxiliaryEmissionControlRunTime(firstDevice + 4, TimeSpan.FromSeconds(4294967295), TimeSpan.FromSeconds(4294967295)), pid.Decode(data)[4]);
        }
    }

    [TestMethod]
    public void Reads_nox_concentrations()
        => PidAssert.Decodes(Pids.NoxConcentrations, 0x83,
                             ("00FFFFFFFFFFFFFFFF", new(null, null, null, null)),
                             ("0F0000000000000000", new(0, 0, 0, 0)),
                             ("0F0064012C01F402BC", new(100, 300, 500, 700)),
                             ("050064012C01F402BC", new(100, null, 500, null)),
                             ("0A0064012C01F402BC", new(null, 300, null, 700)),
                             ("0FFFFFFFFFFFFFFFFF", new(65535, 65535, 65535, 65535)));

    [TestMethod]
    public void Ignores_nox_sensors_without_result()
        => PidAssert.Decodes(Pids.NoxConcentrations, 0x83,
                             ("1FFFFF012C01F402BC", new(null, 300, 500, 700)),
                             ("2F0064FFFF01F402BC", new(100, null, 500, 700)),
                             ("4F0064012CFFFF02BC", new(100, 300, null, 700)),
                             ("8F0064012C01F4FFFF", new(100, 300, 500, null)));

    [TestMethod]
    public void Reads_intake_manifold_surface_temperature()
        => PidAssert.HasRange(Pids.IntakeManifoldSurfaceTemperature, 0x84,
                              ("00", Celsius(-40)),
                              ("5A", Celsius(50)),
                              ("FF", Celsius(215)));

    [TestMethod]
    public void Reads_nox_control_system()
        => PidAssert.Decodes(Pids.NoxControlSystem, 0x85,
                             ("00FFFFFFFFFFFFFFFFFF", new(null, null, null, null)),
                             ("0F000000000000000000", new(LitersPerHour(0), LitersPerHour(0), Percent(0), TimeSpan.Zero)),
                             ("0F006400C89900000E10", new(LitersPerHour(0.5), LitersPerHour(1), Percent(60), TimeSpan.FromHours(1))),
                             ("05006400C89900000E10", new(LitersPerHour(0.5), null, Percent(60), null)),
                             ("0A006400C89900000E10", new(null, LitersPerHour(1), null, TimeSpan.FromHours(1))),
                             ("0FFFFFFFFFFFFFFFFFFF", new(LitersPerHour(327.675), LitersPerHour(327.675), Percent(100), TimeSpan.FromSeconds(4294967295))));

    [TestMethod]
    public void Reads_particulate_matter_concentrations()
        => PidAssert.Decodes(Pids.ParticulateMatterConcentrations, 0x86,
                             ("00FFFFFFFF", new(null, null)),
                             ("0300000000", new(MilligramsPerCubicMeter(0), MilligramsPerCubicMeter(0))),
                             ("0100640000", new(MilligramsPerCubicMeter(1.25), null)),
                             ("0200000064", new(null, MilligramsPerCubicMeter(1.25))),
                             ("03FFFFFFFF", new(MilligramsPerCubicMeter(819.1875), MilligramsPerCubicMeter(819.1875))));

    [TestMethod]
    public void Reads_intake_manifold_pressures()
        => PidAssert.Decodes(Pids.IntakeManifoldPressures, 0x87,
                             ("00FFFFFFFF", new(null, null)),
                             ("0300000000", new(Kilopascals(0), Kilopascals(0))),
                             ("010CB00000", new(Kilopascals(101.5), null)),
                             ("0200000CB0", new(null, Kilopascals(101.5))),
                             ("03FFFFFFFF", new(Kilopascals(2047.96875), Kilopascals(2047.96875))));

    [TestMethod]
    public void Reads_inducement_system()
        => PidAssert.Decodes(Pids.InducementSystem, 0x88,
                             ("00000000000000000000000000", new(false, InducementReasons.None, Kilometers(0), Block(0, 0), Block(0, 0), Block(0, 0), Block(0, 0))),
                             ("81218400641388012C019001F4", new(true, InducementReasons.ReagentLevelTooLow, Kilometers(5000),
                                                                Block(InducementReasons.ReagentLevelTooLow, 100),
                                                                Block(InducementReasons.IncorrectReagent, 300),
                                                                Block(InducementReasons.ReagentConsumptionDeviation, 400),
                                                                Block(InducementReasons.NoxEmissionsTooHigh, 500))),
                             ("0A000000000000000000000000", new(false, InducementReasons.IncorrectReagent | InducementReasons.NoxEmissionsTooHigh, Kilometers(0), Block(0, 0), Block(0, 0), Block(0, 0), Block(0, 0))),
                             ("FFFFFFFFFFFFFFFFFFFFFFFFFF", new(true, (InducementReasons)15, Kilometers(65535),
                                                                Block((InducementReasons)15, 65535), Block((InducementReasons)15, 65535), Block((InducementReasons)15, 65535), Block((InducementReasons)15, 65535))));

    [TestMethod]
    public void Reads_diesel_aftertreatment()
        => PidAssert.Decodes(Pids.DieselAftertreatment, 0x8B,
                             ("00FFFFFFFFFFFF", new(null, null, null, null, null, null, null)),
                             ("7F000000000000", new(false, ParticulateFilterRegenerationType.Passive, false, false, Percent(0), TimeSpan.Zero, Kilometers(0))),
                             ("7F0333025801F4", new(true, ParticulateFilterRegenerationType.Active, false, false, Percent(20), TimeSpan.FromHours(10), Kilometers(500))),
                             ("550C33025801F4", new(false, null, true, null, Percent(20), null, Kilometers(500))),
                             ("2A0C33025801F4", new(null, ParticulateFilterRegenerationType.Passive, null, true, null, TimeSpan.FromHours(10), null)),
                             ("7FFFFFFFFFFFFF", new(true, ParticulateFilterRegenerationType.Active, true, true, Percent(100), TimeSpan.FromMinutes(65535), Kilometers(65535))));

    [TestMethod]
    public void Reads_oxygen_concentrations()
        => PidAssert.Decodes(Pids.OxygenConcentrations, 0x8C,
                             ("00FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF", new(new(null, null), new(null, null), new(null, null), new(null, null))),
                             ("FF00000000000000000000000000000000", new(new(Percent(0), 0), new(Percent(0), 0), new(Percent(0), 0), new(Percent(0), 0))),
                             ("FF333366669999CCCC1000200030004000", new(new(Percent(20), 0.5), new(Percent(40), 1), new(Percent(60), 1.5), new(Percent(80), 2))),
                             ("21333366669999CCCC1000200030004000", new(new(Percent(20), null), new(null, 1), new(null, null), new(null, null))),
                             ("84333366669999CCCC1000200030004000", new(new(null, null), new(null, null), new(Percent(60), null), new(null, 2))),
                             ("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF", new(new(Percent(100), 7.9998779296875), new(Percent(100), 7.9998779296875), new(Percent(100), 7.9998779296875), new(Percent(100), 7.9998779296875))));

    [TestMethod]
    public void Reads_throttle_position()
        => PidAssert.HasRange(Pids.ThrottlePositionG, 0x8D,
                              ("00", Percent(0)),
                              ("33", Percent(20)),
                              ("FF", Percent(100)));

    [TestMethod]
    public void Reads_engine_friction_percent_torque()
        => PidAssert.HasRange(Pids.EngineFrictionPercentTorque, 0x8E,
                              ("00", Percent(-125)),
                              ("87", Percent(10)),
                              ("FF", Percent(130)));

    [TestMethod]
    public void Reads_particulate_matter_sensors()
        => PidAssert.Decodes(Pids.ParticulateMatterSensors, 0x8F,
                             ("00FFFFFFFFFFFF", new(new(null, null, null), new(null, null, null))),
                             ("0F000000000000", new(new(false, false, Percent(0)), new(false, false, Percent(0)))),
                             ("0F0109C4022710", new(new(true, false, Percent(25)), new(false, true, Percent(100)))),
                             ("060109C4022710", new(new(null, null, Percent(25)), new(false, true, null))),
                             ("090109C4022710", new(new(true, false, null), new(null, null, Percent(100)))),
                             ("0F007FFF008000", new(new(false, false, Percent(327.67)), new(false, false, Percent(-327.68)))));

    [TestMethod]
    public void Reads_wwh_obd_vehicle_information()
        => PidAssert.Decodes(Pids.WwhObdVehicleInformation, 0x90,
                             ("000000", new(IndicatorDisplayStrategy.Nondiscriminatory, IndicatorStatus.Off, true, TimeSpan.Zero)),
                             ("450064", new(IndicatorDisplayStrategy.Discriminatory, IndicatorStatus.OnDemand, false, TimeSpan.FromHours(100))),
                             ("090064", new(IndicatorDisplayStrategy.Discriminatory, IndicatorStatus.Brief, true, TimeSpan.FromHours(100))),
                             ("0C0064", new(IndicatorDisplayStrategy.Nondiscriminatory, IndicatorStatus.Continuous, true, TimeSpan.FromHours(100))),
                             ("380064", new(IndicatorDisplayStrategy.Nondiscriminatory, IndicatorStatus.Error, true, TimeSpan.FromHours(100))),
                             ("030064", new(null, IndicatorStatus.Off, true, TimeSpan.FromHours(100))),
                             ("3C0064", new(IndicatorDisplayStrategy.Nondiscriminatory, null, true, TimeSpan.FromHours(100))),
                             ("FFFFFF", new(null, null, false, TimeSpan.FromHours(65535))));

    [TestMethod]
    public void Reads_wwh_obd_ecu_information()
        => PidAssert.Decodes(Pids.WwhObdEcuInformation, 0x91,
                             ("0000000000", new(IndicatorStatus.Off, TimeSpan.Zero, TimeSpan.Zero)),
                             ("01006400C8", new(IndicatorStatus.OnDemand, TimeSpan.FromHours(100), TimeSpan.FromHours(200))),
                             ("02006400C8", new(IndicatorStatus.Brief, TimeSpan.FromHours(100), TimeSpan.FromHours(200))),
                             ("03006400C8", new(IndicatorStatus.Continuous, TimeSpan.FromHours(100), TimeSpan.FromHours(200))),
                             ("0E006400C8", new(IndicatorStatus.Error, TimeSpan.FromHours(100), TimeSpan.FromHours(200))),
                             ("FFFFFFFFFF", new(null, TimeSpan.FromHours(65535), TimeSpan.FromHours(65535))));

    [TestMethod]
    public void Reads_diesel_fuel_control_status()
        => PidAssert.Decodes(Pids.DieselFuelControlStatus, 0x92,
                             ("00FF", new(new(null, null, null, null), new(null, null, null, null))),
                             ("FF00", new(new(false, false, false, false), new(false, false, false, false))),
                             ("FF21", new(new(true, false, false, false), new(false, true, false, false))),
                             ("FF84", new(new(false, false, true, false), new(false, false, false, true))),
                             ("5AFF", new(new(null, true, null, true), new(true, null, true, null))),
                             ("FFFF", new(new(true, true, true, true), new(true, true, true, true))));

    [TestMethod]
    public void Reads_cumulative_continuous_indicator_time()
        => PidAssert.Decodes(Pids.CumulativeContinuousIndicatorTime, 0x93,
                             ("00FFFF", null),
                             ("010000", TimeSpan.Zero),
                             ("0103E8", TimeSpan.FromHours(1000)),
                             ("01FFFF", TimeSpan.FromHours(65535)));

    [TestMethod]
    public void Reads_nox_inducement_status()
        => PidAssert.Decodes(Pids.NoxInducementStatus, 0x94,
                             ("00FFFFFFFFFFFFFFFFFFFFFF", new(null, null, null, null, null, null, null, null, null)),
                             ("3F0000000000000000000000", new(false, InducementLevelStatus.Inactive, InducementLevelStatus.Inactive, InducementLevelStatus.Inactive, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero)),
                             ("3F0D000A0014001E00280032", new(true, InducementLevelStatus.Active, InducementLevelStatus.Enabled, InducementLevelStatus.Inactive, TimeSpan.FromHours(10), TimeSpan.FromHours(20), TimeSpan.FromHours(30), TimeSpan.FromHours(40), TimeSpan.FromHours(50))),
                             ("1572000A0014001E00280032", new(false, InducementLevelStatus.Enabled, InducementLevelStatus.Active, null, null, TimeSpan.FromHours(20), null, TimeSpan.FromHours(40), null)),
                             ("2A47000A0014001E00280032", new(null, null, InducementLevelStatus.Inactive, InducementLevelStatus.Active, TimeSpan.FromHours(10), null, TimeSpan.FromHours(30), null, TimeSpan.FromHours(50))),
                             ("3FFFFFFFFFFFFFFFFFFFFFFF", new(true, null, null, null, TimeSpan.FromHours(65535), TimeSpan.FromHours(65535), TimeSpan.FromHours(65535), TimeSpan.FromHours(65535), TimeSpan.FromHours(65535))));

    [TestMethod]
    public void Reads_exhaust_gas_temperatures()
    {
        Check(Pids.ExhaustGasTemperaturesBank1Sensors5To8, 0x98);
        Check(Pids.ExhaustGasTemperaturesBank2Sensors5To8, 0x99);

        static void Check(Pid<ExhaustGasTemperaturesSensors5To8> pid, byte id)
            => PidAssert.Decodes(pid, id,
                                 ("00FFFFFFFFFFFFFFFF", new(null, null, null, null)),
                                 ("0F0000000000000000", new(Celsius(-40), Celsius(-40), Celsius(-40), Celsius(-40))),
                                 ("0F0578096015181900", new(Celsius(100), Celsius(200), Celsius(500), Celsius(600))),
                                 ("050578096015181900", new(Celsius(100), null, Celsius(500), null)),
                                 ("0A0578096015181900", new(null, Celsius(200), null, Celsius(600))),
                                 ("0FFFFFFFFFFFFFFFFF", new(Celsius(6513.5), Celsius(6513.5), Celsius(6513.5), Celsius(6513.5))));
    }

    [TestMethod]
    public void Reads_oxygen_concentrations_of_sensors_3_and_4()
        => PidAssert.Decodes(Pids.OxygenConcentrationsSensors3And4, 0x9C,
                             ("00FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF", new(new(null, null), new(null, null), new(null, null), new(null, null))),
                             ("FF00000000000000000000000000000000", new(new(Percent(0), 0), new(Percent(0), 0), new(Percent(0), 0), new(Percent(0), 0))),
                             ("FF333366669999CCCC1000200030004000", new(new(Percent(20), 0.5), new(Percent(40), 1), new(Percent(60), 1.5), new(Percent(80), 2))),
                             ("21333366669999CCCC1000200030004000", new(new(Percent(20), null), new(null, 1), new(null, null), new(null, null))),
                             ("84333366669999CCCC1000200030004000", new(new(null, null), new(null, null), new(Percent(60), null), new(null, 2))),
                             ("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF", new(new(Percent(100), 7.9998779296875), new(Percent(100), 7.9998779296875), new(Percent(100), 7.9998779296875), new(Percent(100), 7.9998779296875))));

    [TestMethod]
    public void Reads_fuel_mass_rates()
        => PidAssert.Decodes(Pids.FuelMassRates, 0x9D,
                             ("00000000", new(GramsPerSecond(0), GramsPerSecond(0))),
                             ("0019004B", new(GramsPerSecond(0.5), GramsPerSecond(1.5))),
                             ("FFFFFFFF", new(GramsPerSecond(1310.7), GramsPerSecond(1310.7))));

    [TestMethod]
    public void Reads_exhaust_mass_flow()
        => PidAssert.HasRange(Pids.ExhaustMassFlow, 0x9E,
                              ("0000", KilogramsPerHour(0)),
                              ("01F4", KilogramsPerHour(100)),
                              ("FFFF", KilogramsPerHour(13107)));

    private static Percentage Percent(double value) => Percentage.FromPercent(value);

    private static Temperature Celsius(double value) => Temperature.FromCelsius(value);

    private static Pressure Kilopascals(double value) => Pressure.FromKilopascals(value);

    private static Distance Kilometers(double value) => Distance.FromKilometers(value);

    private static MassFlow GramsPerSecond(double value) => MassFlow.FromGramsPerSecond(value);

    private static MassFlow KilogramsPerHour(double value) => MassFlow.FromKilogramsPerHour(value);

    private static VolumeFlow LitersPerHour(double value) => VolumeFlow.FromLitersPerHour(value);

    private static MassConcentration MilligramsPerCubicMeter(double value) => MassConcentration.FromMilligramsPerCubicMeter(value);

    private static InducementHistoryBlock Block(InducementReasons reasons, double kilometers) => new(reasons, Kilometers(kilometers));

    #endregion
}