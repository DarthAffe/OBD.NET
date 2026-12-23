using System.Collections.Generic;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Commands;

public static partial class Pids
{
    #region Properties & Fields

    /// <summary>
    /// PID 20: The numbers of the PIDs from 21 to 40 that are supported.
    /// </summary>
    public static readonly Pid<IReadOnlyList<byte>> SupportedPids21To40 = CreateSupportedPids(0x20, "Supported PIDs 21-40");

    /// <summary>
    /// PID 21: The distance traveled with the check-engine light (MIL) on.
    /// </summary>
    public static readonly Pid<Distance> DistanceTraveledWithMilOn = CreateDistance(0x21, "Distance traveled with MIL on");

    /// <summary>
    /// PID 22: The fuel rail pressure, relative to the vacuum in the intake manifold.
    /// </summary>
    public static readonly Pid<Pressure> FuelRailPressure = new(0x22, "Fuel rail pressure", 2, d => Pressure.FromKilopascals(d.UInt16(0) * 79 / 1000.0))
    {
        Range = new(Pressure.FromKilopascals(0), Pressure.FromKilopascals(5177.265))
    };

    /// <summary>
    /// PID 23: The fuel rail pressure of diesel engines and gasoline engines with direct injection, relative to the surrounding air.
    /// </summary>
    public static readonly Pid<Pressure> FuelRailGaugePressure = new(0x23, "Fuel rail gauge pressure", 2, d => Pressure.FromKilopascals(d.UInt16(0) * 10))
    {
        Range = new(Pressure.FromKilopascals(0), Pressure.FromKilopascals(655350))
    };

    /// <summary>
    /// PID 24: The air-fuel equivalence ratio (lambda) and the voltage of wide-range oxygen sensor 1.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorVoltage> OxygenSensor1WideRangeVoltage = CreateWideRangeOxygenSensorVoltage(0x24, "Oxygen sensor 1 wide-range voltage");

    /// <summary>
    /// PID 25: The air-fuel equivalence ratio (lambda) and the voltage of wide-range oxygen sensor 2.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorVoltage> OxygenSensor2WideRangeVoltage = CreateWideRangeOxygenSensorVoltage(0x25, "Oxygen sensor 2 wide-range voltage");

    /// <summary>
    /// PID 26: The air-fuel equivalence ratio (lambda) and the voltage of wide-range oxygen sensor 3.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorVoltage> OxygenSensor3WideRangeVoltage = CreateWideRangeOxygenSensorVoltage(0x26, "Oxygen sensor 3 wide-range voltage");

    /// <summary>
    /// PID 27: The air-fuel equivalence ratio (lambda) and the voltage of wide-range oxygen sensor 4.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorVoltage> OxygenSensor4WideRangeVoltage = CreateWideRangeOxygenSensorVoltage(0x27, "Oxygen sensor 4 wide-range voltage");

    /// <summary>
    /// PID 28: The air-fuel equivalence ratio (lambda) and the voltage of wide-range oxygen sensor 5.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorVoltage> OxygenSensor5WideRangeVoltage = CreateWideRangeOxygenSensorVoltage(0x28, "Oxygen sensor 5 wide-range voltage");

    /// <summary>
    /// PID 29: The air-fuel equivalence ratio (lambda) and the voltage of wide-range oxygen sensor 6.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorVoltage> OxygenSensor6WideRangeVoltage = CreateWideRangeOxygenSensorVoltage(0x29, "Oxygen sensor 6 wide-range voltage");

    /// <summary>
    /// PID 2A: The air-fuel equivalence ratio (lambda) and the voltage of wide-range oxygen sensor 7.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorVoltage> OxygenSensor7WideRangeVoltage = CreateWideRangeOxygenSensorVoltage(0x2A, "Oxygen sensor 7 wide-range voltage");

    /// <summary>
    /// PID 2B: The air-fuel equivalence ratio (lambda) and the voltage of wide-range oxygen sensor 8.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorVoltage> OxygenSensor8WideRangeVoltage = CreateWideRangeOxygenSensorVoltage(0x2B, "Oxygen sensor 8 wide-range voltage");

    /// <summary>
    /// PID 2C: The commanded exhaust gas recirculation (EGR).
    /// </summary>
    public static readonly Pid<Percentage> CommandedEgr = CreatePercentage(0x2C, "Commanded EGR");

    /// <summary>
    /// PID 2D: The difference between the actual and the commanded exhaust gas recirculation (EGR). Negative values are less than commanded.
    /// </summary>
    public static readonly Pid<Percentage> EgrError = CreateSignedPercentage(0x2D, "EGR error");

    /// <summary>
    /// PID 2E: The commanded purge of the evaporative system.
    /// </summary>
    public static readonly Pid<Percentage> CommandedEvaporativePurge = CreatePercentage(0x2E, "Commanded evaporative purge");

    /// <summary>
    /// PID 2F: The level of the fuel tank.
    /// </summary>
    public static readonly Pid<Percentage> FuelTankLevel = CreatePercentage(0x2F, "Fuel tank level");

    /// <summary>
    /// PID 30: The number of times the engine warmed up since the trouble codes were cleared.
    /// </summary>
    public static readonly Pid<int> WarmUpsSinceCodesCleared = new(0x30, "Warm-ups since codes cleared", 1, d => d[0])
    {
        Range = new(0, 255)
    };

    /// <summary>
    /// PID 31: The distance traveled since the trouble codes were cleared.
    /// </summary>
    public static readonly Pid<Distance> DistanceTraveledSinceCodesCleared = CreateDistance(0x31, "Distance traveled since codes cleared");

    /// <summary>
    /// PID 32: The vapor pressure of the evaporative system, relative to the surrounding air.
    /// </summary>
    public static readonly Pid<Pressure> EvaporativeSystemVaporPressure = new(0x32, "Evaporative system vapor pressure", 2, d => Pressure.FromPascals(d.Int16(0) / 4.0))
    {
        Range = new(Pressure.FromPascals(-8192), Pressure.FromPascals(8191.75))
    };

    /// <summary>
    /// PID 33: The absolute pressure of the surrounding air.
    /// </summary>
    public static readonly Pid<Pressure> AbsoluteBarometricPressure = new(0x33, "Absolute barometric pressure", 1, d => Pressure.FromKilopascals(d[0]))
    {
        Range = new(Pressure.FromKilopascals(0), Pressure.FromKilopascals(255))
    };

    /// <summary>
    /// PID 34: The air-fuel equivalence ratio (lambda) and the current of wide-range oxygen sensor 1.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorCurrent> OxygenSensor1WideRangeCurrent = CreateWideRangeOxygenSensorCurrent(0x34, "Oxygen sensor 1 wide-range current");

    /// <summary>
    /// PID 35: The air-fuel equivalence ratio (lambda) and the current of wide-range oxygen sensor 2.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorCurrent> OxygenSensor2WideRangeCurrent = CreateWideRangeOxygenSensorCurrent(0x35, "Oxygen sensor 2 wide-range current");

    /// <summary>
    /// PID 36: The air-fuel equivalence ratio (lambda) and the current of wide-range oxygen sensor 3.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorCurrent> OxygenSensor3WideRangeCurrent = CreateWideRangeOxygenSensorCurrent(0x36, "Oxygen sensor 3 wide-range current");

    /// <summary>
    /// PID 37: The air-fuel equivalence ratio (lambda) and the current of wide-range oxygen sensor 4.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorCurrent> OxygenSensor4WideRangeCurrent = CreateWideRangeOxygenSensorCurrent(0x37, "Oxygen sensor 4 wide-range current");

    /// <summary>
    /// PID 38: The air-fuel equivalence ratio (lambda) and the current of wide-range oxygen sensor 5.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorCurrent> OxygenSensor5WideRangeCurrent = CreateWideRangeOxygenSensorCurrent(0x38, "Oxygen sensor 5 wide-range current");

    /// <summary>
    /// PID 39: The air-fuel equivalence ratio (lambda) and the current of wide-range oxygen sensor 6.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorCurrent> OxygenSensor6WideRangeCurrent = CreateWideRangeOxygenSensorCurrent(0x39, "Oxygen sensor 6 wide-range current");

    /// <summary>
    /// PID 3A: The air-fuel equivalence ratio (lambda) and the current of wide-range oxygen sensor 7.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorCurrent> OxygenSensor7WideRangeCurrent = CreateWideRangeOxygenSensorCurrent(0x3A, "Oxygen sensor 7 wide-range current");

    /// <summary>
    /// PID 3B: The air-fuel equivalence ratio (lambda) and the current of wide-range oxygen sensor 8.
    /// </summary>
    public static readonly Pid<WideRangeOxygenSensorCurrent> OxygenSensor8WideRangeCurrent = CreateWideRangeOxygenSensorCurrent(0x3B, "Oxygen sensor 8 wide-range current");

    /// <summary>
    /// PID 3C: The catalyst temperature of bank 1 at sensor 1.
    /// </summary>
    public static readonly Pid<Temperature> CatalystTemperatureBank1Sensor1 = CreateCatalystTemperature(0x3C, "Catalyst temperature bank 1 sensor 1");

    /// <summary>
    /// PID 3D: The catalyst temperature of bank 2 at sensor 1.
    /// </summary>
    public static readonly Pid<Temperature> CatalystTemperatureBank2Sensor1 = CreateCatalystTemperature(0x3D, "Catalyst temperature bank 2 sensor 1");

    /// <summary>
    /// PID 3E: The catalyst temperature of bank 1 at sensor 2.
    /// </summary>
    public static readonly Pid<Temperature> CatalystTemperatureBank1Sensor2 = CreateCatalystTemperature(0x3E, "Catalyst temperature bank 1 sensor 2");

    /// <summary>
    /// PID 3F: The catalyst temperature of bank 2 at sensor 2.
    /// </summary>
    public static readonly Pid<Temperature> CatalystTemperatureBank2Sensor2 = CreateCatalystTemperature(0x3F, "Catalyst temperature bank 2 sensor 2");

    #endregion
}