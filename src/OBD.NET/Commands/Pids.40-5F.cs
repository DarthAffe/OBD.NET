using System;
using System.Collections.Generic;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Commands;

public static partial class Pids
{
    #region Properties & Fields

    /// <summary>
    /// PID 40: The numbers of the PIDs from 41 to 60 that are supported.
    /// </summary>
    public static readonly Pid<IReadOnlyList<byte>> SupportedPids41To60 = CreateSupportedPids(0x40, "Supported PIDs 41-60");

    /// <summary>
    /// PID 41: The tests that are enabled and completed in the current drive cycle.
    /// </summary>
    public static readonly Pid<DriveCycleMonitorStatus> MonitorStatusThisDriveCycle = new(0x41, "Monitor status this drive cycle", 4, DecodeDriveCycleMonitorStatus);

    /// <summary>
    /// PID 42: The supply voltage of the control module.
    /// </summary>
    public static readonly Pid<Voltage> ControlModuleVoltage = new(0x42, "Control module voltage", 2, d => Voltage.FromVolts(d.UInt16(0) / 1000.0))
    {
        Range = new(Voltage.FromVolts(0), Voltage.FromVolts(65.535))
    };

    /// <summary>
    /// PID 43: The air in the cylinders, compared to the maximum without charging. Turbocharged engines can report more than 100 %.
    /// </summary>
    public static readonly Pid<Percentage> AbsoluteEngineLoad = new(0x43, "Absolute engine load", 2, d => Percentage.FromPercent(d.UInt16(0) * 100 / 255.0))
    {
        Range = new(Percentage.FromPercent(0), Percentage.FromPercent(25700))
    };

    /// <summary>
    /// PID 44: The commanded air-fuel equivalence ratio (lambda). 1 is the ideal mixture, lower values are rich and higher ones lean.
    /// </summary>
    public static readonly Pid<double> CommandedLambda = new(0x44, "Commanded lambda", 2, d => DecodeLambda(d.UInt16(0)))
    {
        Range = new(0, 1.999969482421875)
    };

    /// <summary>
    /// PID 45: The position of the throttle, relative to the learned closed position.
    /// </summary>
    public static readonly Pid<Percentage> RelativeThrottlePosition = CreatePercentage(0x45, "Relative throttle position");

    /// <summary>
    /// PID 46: The temperature of the surrounding air.
    /// </summary>
    public static readonly Pid<Temperature> AmbientAirTemperature = CreateTemperature(0x46, "Ambient air temperature");

    /// <summary>
    /// PID 47: The position of the throttle, measured by sensor B.
    /// </summary>
    public static readonly Pid<Percentage> ThrottlePositionB = CreatePercentage(0x47, "Throttle position B");

    /// <summary>
    /// PID 48: The position of the throttle, measured by sensor C.
    /// </summary>
    public static readonly Pid<Percentage> ThrottlePositionC = CreatePercentage(0x48, "Throttle position C");

    /// <summary>
    /// PID 49: The position of the accelerator pedal, measured by sensor D.
    /// </summary>
    public static readonly Pid<Percentage> AcceleratorPedalPositionD = CreatePercentage(0x49, "Accelerator pedal position D");

    /// <summary>
    /// PID 4A: The position of the accelerator pedal, measured by sensor E.
    /// </summary>
    public static readonly Pid<Percentage> AcceleratorPedalPositionE = CreatePercentage(0x4A, "Accelerator pedal position E");

    /// <summary>
    /// PID 4B: The position of the accelerator pedal, measured by sensor F.
    /// </summary>
    public static readonly Pid<Percentage> AcceleratorPedalPositionF = CreatePercentage(0x4B, "Accelerator pedal position F");

    /// <summary>
    /// PID 4C: The commanded position of the throttle.
    /// </summary>
    public static readonly Pid<Percentage> CommandedThrottleActuator = CreatePercentage(0x4C, "Commanded throttle actuator");

    /// <summary>
    /// PID 4D: The time the engine was running with the check-engine light (MIL) on.
    /// </summary>
    public static readonly Pid<TimeSpan> RunTimeWithMilOn = CreateRunTime(0x4D, "Run time with MIL on");

    /// <summary>
    /// PID 4E: The time the engine was running since the trouble codes were cleared.
    /// </summary>
    public static readonly Pid<TimeSpan> RunTimeSinceCodesCleared = CreateRunTime(0x4E, "Run time since codes cleared");

    /// <summary>
    /// PID 4F: The highest values of the wide-range oxygen sensors and the intake manifold pressure. Cars that report one use a different scale for the related PIDs.
    /// </summary>
    public static readonly Pid<SensorMaximums> SensorMaximums = new(0x4F, "Sensor maximums", 4, d =>
    {
        double? lambda = d[0] == 0 ? null : d[0];
        Voltage? oxygenSensorVoltage = d[1] == 0 ? null : Voltage.FromVolts(d[1]);
        Current? oxygenSensorCurrent = d[2] == 0 ? null : Current.FromMilliamperes(d[2]);
        Pressure? intakeManifoldAbsolutePressure = d[3] == 0 ? null : Pressure.FromKilopascals(d[3] * 10);

        return new SensorMaximums(lambda, oxygenSensorVoltage, oxygenSensorCurrent, intakeManifoldAbsolutePressure);
    });

    /// <summary>
    /// PID 50: The highest value of the mass air flow sensor (<see cref="MassAirFlow"/>), or <c>null</c> if the car uses the range defined by the standard.
    /// Cars that report one use a different scale for the related PID.
    /// </summary>
    public static readonly Pid<MassFlow?> MassAirFlowMaximum = new(0x50, "Mass air flow maximum", 4, d => d[0] == 0 ? null : MassFlow.FromGramsPerSecond(d[0] * 10));

    /// <summary>
    /// PID 51: The fuel the car is using at the moment.
    /// </summary>
    public static readonly Pid<FuelType> FuelType = new(0x51, "Fuel type", 1, d => (FuelType)d[0]);

    /// <summary>
    /// PID 52: The amount of alcohol, for example ethanol, in the fuel.
    /// </summary>
    public static readonly Pid<Percentage> AlcoholFuelPercentage = CreatePercentage(0x52, "Alcohol fuel percentage");

    /// <summary>
    /// PID 53: The absolute vapor pressure of the evaporative system.
    /// </summary>
    public static readonly Pid<Pressure> EvaporativeSystemAbsoluteVaporPressure = new(0x53, "Evaporative system absolute vapor pressure", 2, d => Pressure.FromKilopascals(d.UInt16(0) / 200.0))
    {
        Range = new(Pressure.FromKilopascals(0), Pressure.FromKilopascals(327.675))
    };

    /// <summary>
    /// PID 54: The vapor pressure of the evaporative system, relative to the surrounding air. It has a wider range than <see cref="EvaporativeSystemVaporPressure"/>.
    /// </summary>
    public static readonly Pid<Pressure> EvaporativeSystemWideRangeVaporPressure = new(0x54, "Evaporative system wide-range vapor pressure", 2, d => Pressure.FromPascals(d.Int16(0)))
    {
        Range = new(Pressure.FromPascals(-32768), Pressure.FromPascals(32767))
    };

    /// <summary>
    /// PID 55: The short term fuel trims of the secondary oxygen sensors of bank 1 and 3.
    /// </summary>
    public static readonly Pid<FuelTrimBanks1And3> ShortTermSecondaryFuelTrimBanks1And3 = CreateFuelTrimBanks1And3(0x55, "Short term secondary fuel trim banks 1 and 3");

    /// <summary>
    /// PID 56: The long term fuel trims of the secondary oxygen sensors of bank 1 and 3.
    /// </summary>
    public static readonly Pid<FuelTrimBanks1And3> LongTermSecondaryFuelTrimBanks1And3 = CreateFuelTrimBanks1And3(0x56, "Long term secondary fuel trim banks 1 and 3");

    /// <summary>
    /// PID 57: The short term fuel trims of the secondary oxygen sensors of bank 2 and 4.
    /// </summary>
    public static readonly Pid<FuelTrimBanks2And4> ShortTermSecondaryFuelTrimBanks2And4 = CreateFuelTrimBanks2And4(0x57, "Short term secondary fuel trim banks 2 and 4");

    /// <summary>
    /// PID 58: The long term fuel trims of the secondary oxygen sensors of bank 2 and 4.
    /// </summary>
    public static readonly Pid<FuelTrimBanks2And4> LongTermSecondaryFuelTrimBanks2And4 = CreateFuelTrimBanks2And4(0x58, "Long term secondary fuel trim banks 2 and 4");

    /// <summary>
    /// PID 59: The absolute fuel rail pressure.
    /// </summary>
    public static readonly Pid<Pressure> FuelRailAbsolutePressure = new(0x59, "Fuel rail absolute pressure", 2, d => Pressure.FromKilopascals(d.UInt16(0) * 10))
    {
        Range = new(Pressure.FromKilopascals(0), Pressure.FromKilopascals(655350))
    };

    /// <summary>
    /// PID 5A: The position of the accelerator pedal, relative to the learned released position.
    /// </summary>
    public static readonly Pid<Percentage> RelativeAcceleratorPedalPosition = CreatePercentage(0x5A, "Relative accelerator pedal position");

    /// <summary>
    /// PID 5B: The remaining charge of the battery pack of hybrid and electric cars.
    /// </summary>
    public static readonly Pid<Percentage> HybridBatteryRemainingCharge = CreatePercentage(0x5B, "Hybrid battery remaining charge");

    /// <summary>
    /// PID 5C: The temperature of the engine oil.
    /// </summary>
    public static readonly Pid<Temperature> EngineOilTemperature = CreateTemperature(0x5C, "Engine oil temperature");

    /// <summary>
    /// PID 5D: The start of the fuel injection, relative to the top dead center.
    /// </summary>
    public static readonly Pid<Angle> FuelInjectionTiming = new(0x5D, "Fuel injection timing", 2, d => Angle.FromDegrees((d.UInt16(0) / 128.0) - 210))
    {
        Range = new(Angle.FromDegrees(-210), Angle.FromDegrees(301.9921875))
    };

    /// <summary>
    /// PID 5E: The amount of fuel used by the engine.
    /// </summary>
    public static readonly Pid<VolumeFlow> EngineFuelRate = new(0x5E, "Engine fuel rate", 2, d => VolumeFlow.FromLitersPerHour(d.UInt16(0) / 20.0))
    {
        Range = new(VolumeFlow.FromLitersPerHour(0), VolumeFlow.FromLitersPerHour(3276.75))
    };

    /// <summary>
    /// PID 5F: The emission requirements the vehicle is designed for. Only defined for heavy duty vehicles.
    /// </summary>
    public static readonly Pid<EmissionRequirements> EmissionRequirements = new(0x5F, "Emission requirements", 1, d => (EmissionRequirements)d[0]);

    #endregion
}