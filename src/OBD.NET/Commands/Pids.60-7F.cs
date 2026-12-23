using System;
using System.Collections.Generic;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Commands;

public static partial class Pids
{
    #region Properties & Fields

    /// <summary>
    /// PID 60: The numbers of the PIDs from 61 to 80 that are supported.
    /// </summary>
    public static readonly Pid<IReadOnlyList<byte>> SupportedPids61To80 = CreateSupportedPids(0x60, "Supported PIDs 61-80");

    /// <summary>
    /// PID 61: The engine torque demanded by the driver, as a percentage of <see cref="EngineReferenceTorque"/>.
    /// </summary>
    public static readonly Pid<Percentage> DriverDemandEnginePercentTorque = CreatePercentTorque(0x61, "Driver demand engine percent torque");

    /// <summary>
    /// PID 62: The actual engine torque, as a percentage of <see cref="EngineReferenceTorque"/>.
    /// </summary>
    public static readonly Pid<Percentage> ActualEnginePercentTorque = CreatePercentTorque(0x62, "Actual engine percent torque");

    /// <summary>
    /// PID 63: The torque the percentages of the other PIDs refer to. It is a fixed value of the engine.
    /// </summary>
    public static readonly Pid<Torque> EngineReferenceTorque = new(0x63, "Engine reference torque", 2, d => Torque.FromNewtonMeters(d.UInt16(0)))
    {
        Range = new(Torque.FromNewtonMeters(0), Torque.FromNewtonMeters(65535))
    };

    /// <summary>
    /// PID 64: The engine torque at five points of the engine map, as percentages of <see cref="EngineReferenceTorque"/>.
    /// </summary>
    public static readonly Pid<EnginePercentTorquePoints> EnginePercentTorquePoints = new(0x64, "Engine percent torque points", 5, d
        => new EnginePercentTorquePoints(DecodePercentTorque(d[0]), DecodePercentTorque(d[1]), DecodePercentTorque(d[2]), DecodePercentTorque(d[3]), DecodePercentTorque(d[4])));

    /// <summary>
    /// PID 65: The status of auxiliary inputs and outputs, for example if a gear is engaged.
    /// </summary>
    public static readonly Pid<AuxiliaryStatus> AuxiliaryStatus = new(0x65, "Auxiliary status", 2, d
        => new AuxiliaryStatus(d.Bit(0, 0) ? d.Bit(1, 0) : null,
                               d.Bit(0, 1) ? d.Bit(1, 1) : null,
                               d.Bit(0, 2) ? d.Bit(1, 2) : null,
                               d.Bit(0, 3) ? d.Bit(1, 3) : null));

    /// <summary>
    /// PID 66: The amount of air measured by up to two mass air flow sensors (MAF).
    /// </summary>
    public static readonly Pid<MassAirFlowSensors> MassAirFlowSensors = new(0x66, "Mass air flow sensors", 5, d
        => new MassAirFlowSensors(d.Bit(0, 0) ? MassFlow.FromGramsPerSecond(d.UInt16(1) / 32.0) : null,
                                  d.Bit(0, 1) ? MassFlow.FromGramsPerSecond(d.UInt16(3) / 32.0) : null));

    /// <summary>
    /// PID 67: The temperature of the engine coolant measured by up to two sensors.
    /// </summary>
    public static readonly Pid<EngineCoolantTemperatureSensors> EngineCoolantTemperatureSensors = new(0x67, "Engine coolant temperature sensors", 3, d
        => new EngineCoolantTemperatureSensors(ReadTemperature(d, 0, 1),
                                               ReadTemperature(d, 1, 2)));

    /// <summary>
    /// PID 68: The temperature of the intake air measured by up to three sensors per bank.
    /// </summary>
    public static readonly Pid<IntakeAirTemperatureSensors> IntakeAirTemperatureSensors = new(0x68, "Intake air temperature sensors", 7, d
        => new IntakeAirTemperatureSensors(ReadTemperature(d, 0, 1),
                                           ReadTemperature(d, 1, 2),
                                           ReadTemperature(d, 2, 3),
                                           ReadTemperature(d, 3, 4),
                                           ReadTemperature(d, 4, 5),
                                           ReadTemperature(d, 5, 6)));

    /// <summary>
    /// PID 69: The commanded and actual positions of up to two exhaust gas recirculation (EGR) systems.
    /// </summary>
    public static readonly Pid<EgrPositions> EgrPositions = new(0x69, "EGR positions", 7, d
        => new EgrPositions(ReadPercentage(d, 0, 1),
                            ReadPercentage(d, 1, 2),
                            ReadSignedPercentage(d, 2, 3),
                            ReadPercentage(d, 3, 4),
                            ReadPercentage(d, 4, 5),
                            ReadSignedPercentage(d, 5, 6)));

    /// <summary>
    /// PID 6A: The commanded and actual positions of the intake air flow control of diesel engines.
    /// </summary>
    public static readonly Pid<ActuatorPositions> DieselIntakeAirFlowPositions = CreateActuatorPositions(0x6A, "Diesel intake air flow positions");

    /// <summary>
    /// PID 6B: The temperature of the recirculated exhaust gas (EGR).
    /// </summary>
    public static readonly Pid<BankTemperatures> EgrTemperatures = new(0x6B, "EGR temperatures", 5, d
        => new BankTemperatures(ReadEgrTemperature(d, 0, 1),
                                ReadEgrTemperature(d, 1, 2),
                                ReadEgrTemperature(d, 2, 3),
                                ReadEgrTemperature(d, 3, 4)));

    /// <summary>
    /// PID 6C: The commanded and actual positions of up to two throttles. The actual ones are relative to the learned closed position.
    /// </summary>
    public static readonly Pid<ActuatorPositions> ThrottlePositions = CreateActuatorPositions(0x6C, "Throttle positions");

    /// <summary>
    /// PID 6D: The commanded and actual pressures and the temperatures of up to two fuel rails.
    /// </summary>
    public static readonly Pid<FuelPressureControl> FuelPressureControl = new(0x6D, "Fuel pressure control", 11, d
        => new FuelPressureControl(ReadHighPressure(d, 0, 1),
                                   ReadHighPressure(d, 1, 3),
                                   ReadTemperature(d, 2, 5),
                                   ReadHighPressure(d, 3, 6),
                                   ReadHighPressure(d, 4, 8),
                                   ReadTemperature(d, 5, 10)));

    /// <summary>
    /// PID 6E: The commanded and actual pressures of up to two injection pressure control systems.
    /// </summary>
    public static readonly Pid<InjectionPressureControl> InjectionPressureControl = new(0x6E, "Injection pressure control", 9, d
        => new InjectionPressureControl(ReadHighPressure(d, 0, 1),
                                        ReadHighPressure(d, 1, 3),
                                        ReadHighPressure(d, 2, 5),
                                        ReadHighPressure(d, 3, 7)));

    /// <summary>
    /// PID 6F: The pressure at the inlet of the turbocharger compressor, measured by up to two sensors.
    /// </summary>
    public static readonly Pid<CompressorInletPressures> CompressorInletPressures = new(0x6F, "Compressor inlet pressures", 3, d
        => new CompressorInletPressures(ReadCompressorInletPressure(d, 0, 1),
                                        ReadCompressorInletPressure(d, 1, 2)));

    /// <summary>
    /// PID 70: The commanded and actual boost pressures of up to two systems.
    /// </summary>
    public static readonly Pid<BoostPressureControl> BoostPressureControl = new(0x70, "Boost pressure control", 10, d
        => new BoostPressureControl(ReadBoostPressure(d, 0, 1),
                                    ReadBoostPressure(d, 1, 3),
                                    d.Bit(0, 2) ? DecodeBoostControlStatus(d[9]) : null,
                                    ReadBoostPressure(d, 3, 5),
                                    ReadBoostPressure(d, 4, 7),
                                    d.Bit(0, 5) ? DecodeBoostControlStatus(d[9] >> 2) : null));

    /// <summary>
    /// PID 71: The commanded and actual vane positions of up to two turbochargers with variable geometry (VGT).
    /// </summary>
    public static readonly Pid<VariableGeometryTurboControl> VariableGeometryTurboControl = new(0x71, "Variable geometry turbo control", 6, d
        => new VariableGeometryTurboControl(ReadPercentage(d, 0, 1),
                                            ReadPercentage(d, 1, 2),
                                            d.Bit(0, 2) ? DecodeBoostControlStatus(d[5]) : null,
                                            ReadPercentage(d, 3, 3),
                                            ReadPercentage(d, 4, 4),
                                            d.Bit(0, 5) ? DecodeBoostControlStatus(d[5] >> 2) : null));

    /// <summary>
    /// PID 72: The commanded and actual positions of up to two wastegates.
    /// </summary>
    public static readonly Pid<ActuatorPositions> WastegatePositions = CreateActuatorPositions(0x72, "Wastegate positions");

    /// <summary>
    /// PID 73: The exhaust pressures of up to two banks.
    /// </summary>
    public static readonly Pid<ExhaustPressures> ExhaustPressures = new(0x73, "Exhaust pressures", 5, d
        => new ExhaustPressures(ReadExhaustPressure(d, 0, 1),
                                ReadExhaustPressure(d, 1, 3)));

    /// <summary>
    /// PID 74: The rotational speeds of up to two turbochargers.
    /// </summary>
    public static readonly Pid<TurbochargerSpeeds> TurbochargerSpeeds = new(0x74, "Turbocharger speeds", 5, d
        => new TurbochargerSpeeds(d.Bit(0, 0) ? RotationalSpeed.FromRevolutionsPerMinute(d.UInt16(1) * 10) : null,
                                  d.Bit(0, 1) ? RotationalSpeed.FromRevolutionsPerMinute(d.UInt16(3) * 10) : null));

    /// <summary>
    /// PID 75: The temperatures of turbocharger A.
    /// </summary>
    public static readonly Pid<TurbochargerTemperatures> TurbochargerATemperatures = CreateTurbochargerTemperatures(0x75, "Turbocharger A temperatures");

    /// <summary>
    /// PID 76: The temperatures of turbocharger B.
    /// </summary>
    public static readonly Pid<TurbochargerTemperatures> TurbochargerBTemperatures = CreateTurbochargerTemperatures(0x76, "Turbocharger B temperatures");

    /// <summary>
    /// PID 77: The temperatures at the charge air cooler (intercooler).
    /// </summary>
    public static readonly Pid<BankTemperatures> ChargeAirCoolerTemperatures = new(0x77, "Charge air cooler temperatures", 5, d
        => new BankTemperatures(ReadTemperature(d, 0, 1),
                                ReadTemperature(d, 1, 2),
                                ReadTemperature(d, 2, 3),
                                ReadTemperature(d, 3, 4)));

    /// <summary>
    /// PID 78: The exhaust gas temperatures (EGT) of bank 1.
    /// </summary>
    public static readonly Pid<ExhaustGasTemperatures> ExhaustGasTemperaturesBank1 = CreateExhaustGasTemperatures(0x78, "Exhaust gas temperatures (bank 1)");

    /// <summary>
    /// PID 79: The exhaust gas temperatures (EGT) of bank 2.
    /// </summary>
    public static readonly Pid<ExhaustGasTemperatures> ExhaustGasTemperaturesBank2 = CreateExhaustGasTemperatures(0x79, "Exhaust gas temperatures (bank 2)");

    /// <summary>
    /// PID 7A: The pressures at the diesel particulate filter (DPF) of bank 1.
    /// </summary>
    public static readonly Pid<ParticulateFilterPressures> ParticulateFilterPressuresBank1 = CreateParticulateFilterPressures(0x7A, "Diesel particulate filter pressures (bank 1)");

    /// <summary>
    /// PID 7B: The pressures at the diesel particulate filter (DPF) of bank 2.
    /// </summary>
    public static readonly Pid<ParticulateFilterPressures> ParticulateFilterPressuresBank2 = CreateParticulateFilterPressures(0x7B, "Diesel particulate filter pressures (bank 2)");

    /// <summary>
    /// PID 7C: The temperatures at the diesel particulate filters (DPF) of both banks.
    /// </summary>
    public static readonly Pid<ParticulateFilterTemperatures> ParticulateFilterTemperatures = new(0x7C, "Diesel particulate filter temperatures", 9, d
        => new ParticulateFilterTemperatures(ReadHighTemperature(d, 0, 1),
                                             ReadHighTemperature(d, 1, 3),
                                             ReadHighTemperature(d, 2, 5),
                                             ReadHighTemperature(d, 3, 7)));

    /// <summary>
    /// PID 7D: Whether the engine runs in the area in which the emission of nitrogen oxides (NOx) must not exceed a limit.
    /// </summary>
    public static readonly Pid<NotToExceedStatus> NoxNotToExceedStatus = CreateNotToExceedStatus(0x7D, "NOx not-to-exceed status");

    /// <summary>
    /// PID 7E: Whether the engine runs in the area in which the emission of particulate matter (PM) must not exceed a limit.
    /// </summary>
    public static readonly Pid<NotToExceedStatus> ParticulateMatterNotToExceedStatus = CreateNotToExceedStatus(0x7E, "Particulate matter not-to-exceed status");

    /// <summary>
    /// PID 7F: How long the engine has run over its whole life.
    /// </summary>
    public static readonly Pid<EngineRunTimes> EngineRunTimes = new(0x7F, "Engine run times", 13, d
        => new EngineRunTimes(ReadSeconds(d, 0, 1),
                              ReadSeconds(d, 1, 5),
                              ReadSeconds(d, 2, 9)));

    #endregion

    #region Methods

    private static Pid<Percentage> CreatePercentTorque(byte id, string name)
        => new(id, name, 1, d => DecodePercentTorque(d[0]))
        {
            Range = new(Percentage.FromPercent(-125), Percentage.FromPercent(130))
        };

    private static Pid<ActuatorPositions> CreateActuatorPositions(byte id, string name)
        => new(id, name, 5, d => new ActuatorPositions(ReadPercentage(d, 0, 1), ReadPercentage(d, 1, 2), ReadPercentage(d, 2, 3), ReadPercentage(d, 3, 4)));

    private static Pid<TurbochargerTemperatures> CreateTurbochargerTemperatures(byte id, string name)
        => new(id, name, 7, d => new TurbochargerTemperatures(ReadTemperature(d, 0, 1), ReadTemperature(d, 1, 2), ReadHighTemperature(d, 2, 3), ReadHighTemperature(d, 3, 5)));

    private static Pid<ExhaustGasTemperatures> CreateExhaustGasTemperatures(byte id, string name)
        => new(id, name, 9, d => new ExhaustGasTemperatures(ReadHighTemperature(d, 0, 1), ReadHighTemperature(d, 1, 3), ReadHighTemperature(d, 2, 5), ReadHighTemperature(d, 3, 7)));

    // The difference is the only signed one of the three values.
    private static Pid<ParticulateFilterPressures> CreateParticulateFilterPressures(byte id, string name)
        => new(id, name, 7, d => new ParticulateFilterPressures(d.Bit(0, 0) ? Pressure.FromKilopascals(d.Int16(1) / 100.0) : null, ReadExhaustPressure(d, 1, 3), ReadExhaustPressure(d, 2, 5)));

    private static Pid<NotToExceedStatus> CreateNotToExceedStatus(byte id, string name)
        => new(id, name, 1, d => new NotToExceedStatus(d.Bit(0, 0), d.Bit(0, 1), d.Bit(0, 2), d.Bit(0, 3)));

    private static Percentage DecodePercentTorque(byte value) => Percentage.FromPercent(value - 125);

    private static BoostControlStatus DecodeBoostControlStatus(int value) => (BoostControlStatus)(value & 0b11);

    // The first byte tells which of the values the car supports. All following methods return null for the others.

    private static Percentage? ReadPercentage(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? DecodePercentage(data[index]) : null;

    private static Percentage? ReadSignedPercentage(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? DecodeSignedPercentage(data[index]) : null;

    private static Temperature? ReadTemperature(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? DecodeTemperature(data[index]) : null;

    private static Temperature? ReadHighTemperature(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? DecodeHighTemperature(data.UInt16(index)) : null;

    private static Pressure? ReadHighPressure(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? Pressure.FromKilopascals(data.UInt16(index) * 10) : null;

    private static Pressure? ReadBoostPressure(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? Pressure.FromKilopascals(data.UInt16(index) / 32.0) : null;

    private static Pressure? ReadExhaustPressure(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? Pressure.FromKilopascals(data.UInt16(index) / 100.0) : null;

    private static TimeSpan? ReadSeconds(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? TimeSpan.FromSeconds((long)data.UInt32(index)) : null;

    // Sensors with a wide range have their own support bit and use the same byte with a coarser scale.

    private static Temperature? ReadEgrTemperature(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit + 4) ? Temperature.FromCelsius((data[index] * 4) - 40) : ReadTemperature(data, supportBit, index);

    private static Pressure? ReadCompressorInletPressure(ObdData data, int supportBit, int index)
    {
        if (data.Bit(0, supportBit + 2)) return Pressure.FromKilopascals(data[index] * 8);

        return data.Bit(0, supportBit) ? Pressure.FromKilopascals(data[index]) : null;
    }

    #endregion
}