using System;
using System.Collections.Generic;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Commands;

public static partial class Pids
{
    #region Properties & Fields

    /// <summary>
    /// PID 00: The numbers of the PIDs from 01 to 20 that are supported.
    /// </summary>
    public static readonly Pid<IReadOnlyList<byte>> SupportedPids01To20 = CreateSupportedPids(0x00, "Supported PIDs 01-20");

    /// <summary>
    /// PID 01: The check-engine light (MIL), the number of trouble codes and the tests completed since the codes were cleared.
    /// Every ECU only reports its own codes and tests, so use <see cref="ObdClient.QueryAll{T}(Pid{T}, System.Threading.CancellationToken)"/> to get all of them.
    /// </summary>
    public static readonly Pid<MonitorStatus> MonitorStatus = new(0x01, "Monitor status since codes cleared", 4, DecodeMonitorStatus);

    /// <summary>
    /// PID 03: The way both fuel systems are controlled at the moment.
    /// </summary>
    public static readonly Pid<FuelSystemStatus> FuelSystemStatus = new(0x03, "Fuel system status", 2, d => new FuelSystemStatus((FuelSystemState)d[0], (FuelSystemState)d[1]));

    /// <summary>
    /// PID 04: The calculated load of the engine.
    /// </summary>
    public static readonly Pid<Percentage> CalculatedEngineLoad = CreatePercentage(0x04, "Calculated engine load");

    /// <summary>
    /// PID 05: The temperature of the engine coolant.
    /// </summary>
    public static readonly Pid<Temperature> EngineCoolantTemperature = CreateTemperature(0x05, "Engine coolant temperature");

    /// <summary>
    /// PID 06: The short term fuel trim of bank 1. Negative values reduce the amount of fuel, positive ones increase it.
    /// </summary>
    public static readonly Pid<Percentage> ShortTermFuelTrimBank1 = CreateSignedPercentage(0x06, "Short term fuel trim bank 1");

    /// <summary>
    /// PID 07: The long term fuel trim of bank 1. Negative values reduce the amount of fuel, positive ones increase it.
    /// </summary>
    public static readonly Pid<Percentage> LongTermFuelTrimBank1 = CreateSignedPercentage(0x07, "Long term fuel trim bank 1");

    /// <summary>
    /// PID 08: The short term fuel trim of bank 2. Negative values reduce the amount of fuel, positive ones increase it.
    /// </summary>
    public static readonly Pid<Percentage> ShortTermFuelTrimBank2 = CreateSignedPercentage(0x08, "Short term fuel trim bank 2");

    /// <summary>
    /// PID 09: The long term fuel trim of bank 2. Negative values reduce the amount of fuel, positive ones increase it.
    /// </summary>
    public static readonly Pid<Percentage> LongTermFuelTrimBank2 = CreateSignedPercentage(0x09, "Long term fuel trim bank 2");

    /// <summary>
    /// PID 0A: The fuel pressure, relative to the surrounding air.
    /// </summary>
    public static readonly Pid<Pressure> FuelPressure = new(0x0A, "Fuel pressure", 1, d => Pressure.FromKilopascals(d[0] * 3))
    {
        Range = new(Pressure.FromKilopascals(0), Pressure.FromKilopascals(765))
    };

    /// <summary>
    /// PID 0B: The absolute pressure in the intake manifold.
    /// </summary>
    public static readonly Pid<Pressure> IntakeManifoldAbsolutePressure = new(0x0B, "Intake manifold absolute pressure", 1, (d, scale) => scale.Sensors.IntakeManifoldAbsolutePressure is Pressure maximum ? Pressure.FromKilopascals(d[0] * maximum.Kilopascals / 255) : Pressure.FromKilopascals(d[0]))
    {
        Range = new(Pressure.FromKilopascals(0), Pressure.FromKilopascals(255))
    };

    /// <summary>
    /// PID 0C: The speed of the engine.
    /// </summary>
    public static readonly Pid<RotationalSpeed> EngineSpeed = new(0x0C, "Engine speed", 2, d => RotationalSpeed.FromRevolutionsPerMinute(d.UInt16(0) / 4.0))
    {
        Range = new(RotationalSpeed.FromRevolutionsPerMinute(0), RotationalSpeed.FromRevolutionsPerMinute(16383.75))
    };

    /// <summary>
    /// PID 0D: The speed of the vehicle.
    /// </summary>
    public static readonly Pid<Speed> VehicleSpeed = new(0x0D, "Vehicle speed", 1, d => Speed.FromKilometersPerHour(d[0]))
    {
        Range = new(Speed.FromKilometersPerHour(0), Speed.FromKilometersPerHour(255))
    };

    /// <summary>
    /// PID 0E: The timing advance of cylinder 1. Positive values are before the top dead center.
    /// </summary>
    public static readonly Pid<Angle> TimingAdvance = new(0x0E, "Timing advance", 1, d => Angle.FromDegrees((d[0] / 2.0) - 64))
    {
        Range = new(Angle.FromDegrees(-64), Angle.FromDegrees(63.5))
    };

    /// <summary>
    /// PID 0F: The temperature of the intake air.
    /// </summary>
    public static readonly Pid<Temperature> IntakeAirTemperature = CreateTemperature(0x0F, "Intake air temperature");

    /// <summary>
    /// PID 10: The amount of air measured by the mass air flow sensor (MAF).
    /// </summary>
    public static readonly Pid<MassFlow> MassAirFlow = new(0x10, "Mass air flow", 2, (d, scale) => scale.MassAirFlow is MassFlow maximum ? MassFlow.FromGramsPerSecond(d.UInt16(0) * maximum.GramsPerSecond / 65535) : MassFlow.FromGramsPerSecond(d.UInt16(0) / 100.0))
    {
        Range = new(MassFlow.FromGramsPerSecond(0), MassFlow.FromGramsPerSecond(655.35))
    };

    /// <summary>
    /// PID 11: The position of the throttle.
    /// </summary>
    public static readonly Pid<Percentage> ThrottlePosition = CreatePercentage(0x11, "Throttle position");

    /// <summary>
    /// PID 12: The commanded status of the secondary air system.
    /// </summary>
    public static readonly Pid<SecondaryAirStatus> CommandedSecondaryAirStatus = new(0x12, "Commanded secondary air status", 1, d => (SecondaryAirStatus)d[0]);

    /// <summary>
    /// PID 13: The oxygen sensors that are present in a car with up to two banks. Cars support either this PID or <see cref="OxygenSensorsPresent4Banks"/>.
    /// </summary>
    public static readonly Pid<OxygenSensors> OxygenSensorsPresent2Banks = new(0x13, "Oxygen sensors present (2 banks)", 1, d => (OxygenSensors)d[0]);

    /// <summary>
    /// PID 14: The voltage of oxygen sensor 1 and its short term fuel trim.
    /// </summary>
    public static readonly Pid<OxygenSensorVoltage> OxygenSensor1Voltage = CreateOxygenSensorVoltage(0x14, "Oxygen sensor 1 voltage");

    /// <summary>
    /// PID 15: The voltage of oxygen sensor 2 and its short term fuel trim.
    /// </summary>
    public static readonly Pid<OxygenSensorVoltage> OxygenSensor2Voltage = CreateOxygenSensorVoltage(0x15, "Oxygen sensor 2 voltage");

    /// <summary>
    /// PID 16: The voltage of oxygen sensor 3 and its short term fuel trim.
    /// </summary>
    public static readonly Pid<OxygenSensorVoltage> OxygenSensor3Voltage = CreateOxygenSensorVoltage(0x16, "Oxygen sensor 3 voltage");

    /// <summary>
    /// PID 17: The voltage of oxygen sensor 4 and its short term fuel trim.
    /// </summary>
    public static readonly Pid<OxygenSensorVoltage> OxygenSensor4Voltage = CreateOxygenSensorVoltage(0x17, "Oxygen sensor 4 voltage");

    /// <summary>
    /// PID 18: The voltage of oxygen sensor 5 and its short term fuel trim.
    /// </summary>
    public static readonly Pid<OxygenSensorVoltage> OxygenSensor5Voltage = CreateOxygenSensorVoltage(0x18, "Oxygen sensor 5 voltage");

    /// <summary>
    /// PID 19: The voltage of oxygen sensor 6 and its short term fuel trim.
    /// </summary>
    public static readonly Pid<OxygenSensorVoltage> OxygenSensor6Voltage = CreateOxygenSensorVoltage(0x19, "Oxygen sensor 6 voltage");

    /// <summary>
    /// PID 1A: The voltage of oxygen sensor 7 and its short term fuel trim.
    /// </summary>
    public static readonly Pid<OxygenSensorVoltage> OxygenSensor7Voltage = CreateOxygenSensorVoltage(0x1A, "Oxygen sensor 7 voltage");

    /// <summary>
    /// PID 1B: The voltage of oxygen sensor 8 and its short term fuel trim.
    /// </summary>
    public static readonly Pid<OxygenSensorVoltage> OxygenSensor8Voltage = CreateOxygenSensorVoltage(0x1B, "Oxygen sensor 8 voltage");

    /// <summary>
    /// PID 1C: The OBD standard the car conforms to.
    /// </summary>
    public static readonly Pid<ObdStandard> ObdStandard = new(0x1C, "OBD standard", 1, d => (ObdStandard)d[0]);

    /// <summary>
    /// PID 1D: The oxygen sensors that are present in a car with up to four banks. Cars support either this PID or <see cref="OxygenSensorsPresent2Banks"/>.
    /// </summary>
    public static readonly Pid<OxygenSensors> OxygenSensorsPresent4Banks = new(0x1D, "Oxygen sensors present (4 banks)", 1, d =>
    {
        // Two sensors per bank here, but four for the first two banks in the enum.
        int bank1 = d[0] & 0b0000_0011;
        int bank2 = d[0] & 0b0000_1100;
        int banks3And4 = d[0] & 0b1111_0000;

        return (OxygenSensors)(bank1 | (bank2 << 2) | (banks3And4 << 4));
    });

    /// <summary>
    /// PID 1E: Whether the power take-off (PTO), which drives attached machines, is active.
    /// </summary>
    public static readonly Pid<bool> PowerTakeOffActive = new(0x1E, "Power take-off active", 1, d => d.Bit(0, 0));

    /// <summary>
    /// PID 1F: The time since the engine was started.
    /// </summary>
    public static readonly Pid<TimeSpan> RunTimeSinceEngineStart = new(0x1F, "Run time since engine start", 2, d => TimeSpan.FromSeconds((long)d.UInt16(0)))
    {
        Range = new(TimeSpan.Zero, TimeSpan.FromSeconds(65535L))
    };

    #endregion
}