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

    #endregion

    #region Methods

    private static Pid<Percentage> CreatePercentTorque(byte id, string name)
        => new(id, name, 1, d => DecodePercentTorque(d[0]))
        {
            Range = new(Percentage.FromPercent(-125), Percentage.FromPercent(130))
        };

    private static Pid<ActuatorPositions> CreateActuatorPositions(byte id, string name)
        => new(id, name, 5, d => new ActuatorPositions(ReadPercentage(d, 0, 1), ReadPercentage(d, 1, 2), ReadPercentage(d, 2, 3), ReadPercentage(d, 3, 4)));

    private static Percentage DecodePercentTorque(byte value) => Percentage.FromPercent(value - 125);

    // The first byte tells which of the values the car supports. All following methods return null for the others.

    private static Percentage? ReadPercentage(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? DecodePercentage(data[index]) : null;

    private static Percentage? ReadSignedPercentage(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? DecodeSignedPercentage(data[index]) : null;

    private static Temperature? ReadTemperature(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? DecodeTemperature(data[index]) : null;

    private static Pressure? ReadHighPressure(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? Pressure.FromKilopascals(data.UInt16(index) * 10) : null;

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