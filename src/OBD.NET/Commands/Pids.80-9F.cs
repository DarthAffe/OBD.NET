using System;
using System.Collections.Generic;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Commands;

public static partial class Pids
{
    #region Properties & Fields

    /// <summary>
    /// PID 80: The numbers of the PIDs from 81 to A0 that are supported.
    /// </summary>
    public static readonly Pid<IReadOnlyList<byte>> SupportedPids81ToA0 = CreateSupportedPids(0x80, "Supported PIDs 81-A0");

    /// <summary>
    /// PID 81: How long the engine has run with the active auxiliary emission control devices (AECD) 1 to 5. Contains only the devices the car reports.
    /// </summary>
    public static readonly Pid<IReadOnlyList<AuxiliaryEmissionControlRunTime>> AuxiliaryEmissionControlRunTimes1To5 = CreateAuxiliaryEmissionControlRunTimes(0x81, "Auxiliary emission control run times (1-5)", 1);

    /// <summary>
    /// PID 82: How long the engine has run with the active auxiliary emission control devices (AECD) 6 to 10. Contains only the devices the car reports.
    /// </summary>
    public static readonly Pid<IReadOnlyList<AuxiliaryEmissionControlRunTime>> AuxiliaryEmissionControlRunTimes6To10 = CreateAuxiliaryEmissionControlRunTimes(0x82, "Auxiliary emission control run times (6-10)", 6);

    /// <summary>
    /// PID 83: The concentrations of nitrogen oxides (NOx) in the exhaust gas.
    /// </summary>
    public static readonly Pid<NoxConcentrations> NoxConcentrations = new(0x83, "NOx concentrations", 9, d
        => new NoxConcentrations(ReadNoxConcentration(d, 0, 1),
                                 ReadNoxConcentration(d, 1, 3),
                                 ReadNoxConcentration(d, 2, 5),
                                 ReadNoxConcentration(d, 3, 7)));

    /// <summary>
    /// PID 84: The temperature of the surface of the intake manifold.
    /// </summary>
    public static readonly Pid<Temperature> IntakeManifoldSurfaceTemperature = CreateTemperature(0x84, "Intake manifold surface temperature");

    /// <summary>
    /// PID 85: The state of the system that reduces nitrogen oxides (NOx) with a reagent such as AdBlue.
    /// </summary>
    public static readonly Pid<NoxControlSystem> NoxControlSystem = new(0x85, "NOx control system", 10, d
        => new NoxControlSystem(ReadReagentConsumption(d, 0, 1),
                                ReadReagentConsumption(d, 1, 3),
                                ReadPercentage(d, 2, 5),
                                ReadSeconds(d, 3, 6)));

    /// <summary>
    /// PID 86: The concentrations of particulate matter (PM) in the exhaust gas.
    /// </summary>
    public static readonly Pid<ParticulateMatterConcentrations> ParticulateMatterConcentrations = new(0x86, "Particulate matter concentrations", 5, d
        => new ParticulateMatterConcentrations(d.Bit(0, 0) ? MassConcentration.FromMilligramsPerCubicMeter(d.UInt16(1) / 80.0) : null,
                                               d.Bit(0, 1) ? MassConcentration.FromMilligramsPerCubicMeter(d.UInt16(3) / 80.0) : null));

    /// <summary>
    /// PID 87: The absolute pressure in the intake manifold (MAP) measured by up to two sensors, with a higher resolution and range than <see cref="IntakeManifoldAbsolutePressure"/>.
    /// </summary>
    public static readonly Pid<IntakeManifoldPressures> IntakeManifoldPressures = new(0x87, "Intake manifold pressures", 5, d
        => new IntakeManifoldPressures(ReadIntakePressure(d, 0, 1),
                                       ReadIntakePressure(d, 1, 3)));

    /// <summary>
    /// PID 88: The state of the system that asks the driver to act if the selective catalytic reduction (SCR) does not work.
    /// </summary>
    public static readonly Pid<InducementSystem> InducementSystem = new(0x88, "SCR inducement system", 13, d
        => new InducementSystem(d.Bit(0, 7),
                                DecodeInducementReasons(d[0]),
                                Distance.FromKilometers(d.UInt16(5)),
                                new InducementHistoryBlock(DecodeInducementReasons(d[1]), Distance.FromKilometers(d.UInt16(3))),
                                new InducementHistoryBlock(DecodeInducementReasons(d[1] >> 4), Distance.FromKilometers(d.UInt16(7))),
                                new InducementHistoryBlock(DecodeInducementReasons(d[2]), Distance.FromKilometers(d.UInt16(9))),
                                new InducementHistoryBlock(DecodeInducementReasons(d[2] >> 4), Distance.FromKilometers(d.UInt16(11)))));

    /// <summary>
    /// PID 89: How long the engine has run with the active auxiliary emission control devices (AECD) 11 to 15. Contains only the devices the car reports.
    /// </summary>
    public static readonly Pid<IReadOnlyList<AuxiliaryEmissionControlRunTime>> AuxiliaryEmissionControlRunTimes11To15 = CreateAuxiliaryEmissionControlRunTimes(0x89, "Auxiliary emission control run times (11-15)", 11);

    /// <summary>
    /// PID 8A: How long the engine has run with the active auxiliary emission control devices (AECD) 16 to 20. Contains only the devices the car reports.
    /// </summary>
    public static readonly Pid<IReadOnlyList<AuxiliaryEmissionControlRunTime>> AuxiliaryEmissionControlRunTimes16To20 = CreateAuxiliaryEmissionControlRunTimes(0x8A, "Auxiliary emission control run times (16-20)", 16);

    /// <summary>
    /// PID 8B: The state of the diesel particulate filter (DPF) and the NOx adsorber.
    /// </summary>
    public static readonly Pid<DieselAftertreatment> DieselAftertreatment = new(0x8B, "Diesel aftertreatment", 7, d
        => new DieselAftertreatment(d.Bit(0, 0) ? d.Bit(1, 0) : null,
                                    d.Bit(0, 1) ? (d.Bit(1, 1) ? ParticulateFilterRegenerationType.Active : ParticulateFilterRegenerationType.Passive) : null,
                                    d.Bit(0, 2) ? d.Bit(1, 2) : null,
                                    d.Bit(0, 3) ? d.Bit(1, 3) : null,
                                    ReadPercentage(d, 4, 2),
                                    d.Bit(0, 5) ? TimeSpan.FromMinutes((long)d.UInt16(3)) : null,
                                    d.Bit(0, 6) ? Distance.FromKilometers(d.UInt16(5)) : null));

    /// <summary>
    /// PID 8C: The oxygen measured by the wide-range oxygen sensors 1 and 2 of each bank.
    /// </summary>
    public static readonly Pid<OxygenConcentrations> OxygenConcentrations = new(0x8C, "Oxygen concentrations", 17, d
        => new OxygenConcentrations(ReadOxygenConcentration(d, 0),
                                    ReadOxygenConcentration(d, 1),
                                    ReadOxygenConcentration(d, 2),
                                    ReadOxygenConcentration(d, 3)));

    /// <summary>
    /// PID 8D: The absolute position of throttle G.
    /// </summary>
    public static readonly Pid<Percentage> ThrottlePositionG = CreatePercentage(0x8D, "Throttle position G");

    /// <summary>
    /// PID 8E: The torque needed to overcome the friction of the engine, as a percentage of <see cref="EngineReferenceTorque"/>.
    /// </summary>
    public static readonly Pid<Percentage> EngineFrictionPercentTorque = CreatePercentTorque(0x8E, "Engine friction percent torque");

    /// <summary>
    /// PID 8F: The state of the particulate matter sensors (PM).
    /// </summary>
    public static readonly Pid<ParticulateMatterSensors> ParticulateMatterSensors = new(0x8F, "Particulate matter sensors", 7, d
        => new ParticulateMatterSensors(ReadParticulateMatterSensor(d, 0, 1),
                                        ReadParticulateMatterSensor(d, 2, 4)));

    /// <summary>
    /// PID 90: The state of the whole vehicle, as defined by the worldwide harmonized OBD rules (WWH-OBD).
    /// </summary>
    public static readonly Pid<WwhObdVehicleInformation> WwhObdVehicleInformation = new(0x90, "WWH-OBD vehicle information", 3, d
        => new WwhObdVehicleInformation((d[0] & 0b11) == 0b11 ? null : (IndicatorDisplayStrategy)(d[0] & 0b11),
                                        DecodeIndicatorStatus(d[0] >> 2),
                                        !d.Bit(0, 6),
                                        TimeSpan.FromHours(d.UInt16(1))));

    /// <summary>
    /// PID 91: The state of a single ECU, as defined by the worldwide harmonized OBD rules (WWH-OBD).
    /// </summary>
    public static readonly Pid<WwhObdEcuInformation> WwhObdEcuInformation = new(0x91, "WWH-OBD ECU information", 5, d
        => new WwhObdEcuInformation(DecodeIndicatorStatus(d[0]),
                                    TimeSpan.FromHours(d.UInt16(1)),
                                    TimeSpan.FromHours(d.UInt16(3))));

    /// <summary>
    /// PID 92: How the fuel systems are controlled. Only defined for diesel engines.
    /// </summary>
    public static readonly Pid<DieselFuelControlStatus> DieselFuelControlStatus = new(0x92, "Diesel fuel control status", 2, d
        => new DieselFuelControlStatus(ReadDieselFuelControl(d, 0),
                                       ReadDieselFuelControl(d, 4)));

    /// <summary>
    /// PID 93: How long the engine has run in total with a continuously shown malfunction indicator, as defined by the worldwide harmonized OBD rules (WWH-OBD),
    /// or <c>null</c> if the car does not report it.
    /// </summary>
    public static readonly Pid<TimeSpan?> CumulativeContinuousIndicatorTime = new(0x93, "Cumulative continuous malfunction indicator time", 3, d => ReadHours(d, 0, 1));

    /// <summary>
    /// PID 94: The state of the system that warns the driver and asks to act if the control of nitrogen oxides (NOx) does not work.
    /// </summary>
    public static readonly Pid<NoxInducementStatus> NoxInducementStatus = new(0x94, "NOx inducement status", 12, d
        => new NoxInducementStatus(d.Bit(0, 0) ? d.Bit(1, 0) : null,
                                   DecodeInducementLevelStatus(d[1] >> 1),
                                   DecodeInducementLevelStatus(d[1] >> 3),
                                   DecodeInducementLevelStatus(d[1] >> 5),
                                   ReadHours(d, 1, 2),
                                   ReadHours(d, 2, 4),
                                   ReadHours(d, 3, 6),
                                   ReadHours(d, 4, 8),
                                   ReadHours(d, 5, 10)));

    /// <summary>
    /// PID 98: The exhaust gas temperatures (EGT) of bank 1, measured by the sensors 5 to 8. The other sensors are part of <see cref="ExhaustGasTemperaturesBank1"/>.
    /// </summary>
    public static readonly Pid<ExhaustGasTemperaturesSensors5To8> ExhaustGasTemperaturesBank1Sensors5To8 = CreateExhaustGasTemperaturesSensors5To8(0x98, "Exhaust gas temperatures (bank 1, sensors 5-8)");

    /// <summary>
    /// PID 99: The exhaust gas temperatures (EGT) of bank 2, measured by the sensors 5 to 8. The other sensors are part of <see cref="ExhaustGasTemperaturesBank2"/>.
    /// </summary>
    public static readonly Pid<ExhaustGasTemperaturesSensors5To8> ExhaustGasTemperaturesBank2Sensors5To8 = CreateExhaustGasTemperaturesSensors5To8(0x99, "Exhaust gas temperatures (bank 2, sensors 5-8)");

    /// <summary>
    /// PID 9C: The oxygen measured by the wide-range oxygen sensors 3 and 4 of each bank. The other sensors are part of <see cref="OxygenConcentrations"/>.
    /// </summary>
    public static readonly Pid<OxygenConcentrationsSensors3And4> OxygenConcentrationsSensors3And4 = new(0x9C, "Oxygen concentrations (sensors 3-4)", 17, d
        => new OxygenConcentrationsSensors3And4(ReadOxygenConcentration(d, 0),
                                                ReadOxygenConcentration(d, 1),
                                                ReadOxygenConcentration(d, 2),
                                                ReadOxygenConcentration(d, 3)));

    /// <summary>
    /// PID 9D: The mass of the fuel used by the engine and the whole vehicle. <see cref="EngineFuelRate"/> contains the volume.
    /// </summary>
    public static readonly Pid<FuelMassRates> FuelMassRates = new(0x9D, "Fuel mass rates", 4, d
        => new FuelMassRates(MassFlow.FromGramsPerSecond(d.UInt16(0) / 50.0),
                             MassFlow.FromGramsPerSecond(d.UInt16(2) / 50.0)));

    /// <summary>
    /// PID 9E: The mass of the exhaust gas leaving the engine.
    /// </summary>
    public static readonly Pid<MassFlow> ExhaustMassFlow = new(0x9E, "Exhaust mass flow", 2, d => MassFlow.FromKilogramsPerHour(d.UInt16(0) / 5.0))
    {
        Range = new(MassFlow.FromKilogramsPerHour(0), MassFlow.FromKilogramsPerHour(13107))
    };

    #endregion

    #region Methods

    private static Pid<IReadOnlyList<AuxiliaryEmissionControlRunTime>> CreateAuxiliaryEmissionControlRunTimes(byte id, string name, int firstDevice)
        => new(id, name, 41, d =>
        {
            List<AuxiliaryEmissionControlRunTime> runTimes = [];
            for (int i = 0; i < 5; i++)
                if (d.Bit(0, i))
                    runTimes.Add(new AuxiliaryEmissionControlRunTime(firstDevice + i, TimeSpan.FromSeconds((long)d.UInt32(1 + (i * 8))), TimeSpan.FromSeconds((long)d.UInt32(5 + (i * 8)))));

            return runTimes;
        });

    private static Pid<ExhaustGasTemperaturesSensors5To8> CreateExhaustGasTemperaturesSensors5To8(byte id, string name)
        => new(id, name, 9, d => new ExhaustGasTemperaturesSensors5To8(ReadHighTemperature(d, 0, 1), ReadHighTemperature(d, 1, 3), ReadHighTemperature(d, 2, 5), ReadHighTemperature(d, 3, 7)));

    private static InducementReasons DecodeInducementReasons(int value) => (InducementReasons)(value & 0b1111);

    // The highest value means that the status is not available.
    private static IndicatorStatus? DecodeIndicatorStatus(int value)
        => (value & 0b1111) == 0b1111 ? null : (IndicatorStatus)(value & 0b1111);

    // The highest value means that the level is not supported.
    private static InducementLevelStatus? DecodeInducementLevelStatus(int value)
        => (value & 0b11) == 0b11 ? null : (InducementLevelStatus)(value & 0b11);

    private static TimeSpan? ReadHours(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? TimeSpan.FromHours(data.UInt16(index)) : null;

    // The upper four bits of the first byte tell that a sensor is supported, but has no result yet.
    private static int? ReadNoxConcentration(ObdData data, int sensor, int index)
        => data.Bit(0, sensor) && !data.Bit(0, sensor + 4) ? data.UInt16(index) : null;

    private static VolumeFlow? ReadReagentConsumption(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? VolumeFlow.FromLitersPerHour(data.UInt16(index) / 200.0) : null;

    // The concentrations of all sensors are followed by the lambda values of all sensors. The support bits have the same order.
    private static OxygenConcentration ReadOxygenConcentration(ObdData data, int sensor)
        => new(data.Bit(0, sensor) ? Percentage.FromPercent(data.UInt16(1 + (sensor * 2)) * 100 / 65535.0) : null,
               data.Bit(0, sensor + 4) ? data.UInt16(9 + (sensor * 2)) * 8 / 65536.0 : null);

    private static ParticulateMatterSensor ReadParticulateMatterSensor(ObdData data, int supportBit, int index)
        => new(data.Bit(0, supportBit) ? data.Bit(index, 0) : null,
               data.Bit(0, supportBit) ? data.Bit(index, 1) : null,
               data.Bit(0, supportBit + 1) ? Percentage.FromPercent(data.Int16(index + 1) / 100.0) : null);

    // The status bits in the second byte have the same order as the support bits.
    private static DieselFuelControl ReadDieselFuelControl(ObdData data, int firstBit)
        => new(data.Bit(0, firstBit) ? data.Bit(1, firstBit) : null,
               data.Bit(0, firstBit + 1) ? data.Bit(1, firstBit + 1) : null,
               data.Bit(0, firstBit + 2) ? data.Bit(1, firstBit + 2) : null,
               data.Bit(0, firstBit + 3) ? data.Bit(1, firstBit + 3) : null);

    #endregion
}