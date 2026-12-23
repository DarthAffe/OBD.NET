using System;
using System.Collections.Generic;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Commands;

/// <summary>
/// Contains the PIDs defined by the OBD-II standard. Which of them are available depends on the car.
/// </summary>
public static partial class Pids
{
    #region Methods

    // The order in which static fields of different files are initialized is undefined, so everything shared between them has to be a method.

    private static Pid<IReadOnlyList<byte>> CreateSupportedPids(byte id, string name)
        => new(id, name, 4, d =>
        {
            // The last bit of PID E0 would stand for the PID 100, which does not exist.
            int count = Math.Min(32, byte.MaxValue - id);

            List<byte> supportedPids = [];
            for (int i = 0; i < count; i++)
                if (d.Bit(i / 8, 7 - (i % 8)))
                    supportedPids.Add((byte)(id + 1 + i));

            return supportedPids;
        });

    private static Pid<Percentage> CreatePercentage(byte id, string name)
        => new(id, name, 1, d => DecodePercentage(d[0]))
        {
            Range = new(Percentage.FromPercent(0), Percentage.FromPercent(100))
        };

    private static Pid<Percentage> CreateSignedPercentage(byte id, string name)
        => new(id, name, 1, d => DecodeSignedPercentage(d[0]))
        {
            Range = new(Percentage.FromPercent(-100), Percentage.FromPercent(99.21875))
        };

    private static Pid<Percentage> CreatePercentTorque(byte id, string name)
        => new(id, name, 1, d => DecodePercentTorque(d[0]))
        {
            Range = new(Percentage.FromPercent(-125), Percentage.FromPercent(130))
        };

    private static Pid<Temperature> CreateTemperature(byte id, string name)
        => new(id, name, 1, d => DecodeTemperature(d[0]))
        {
            Range = new(Temperature.FromCelsius(-40), Temperature.FromCelsius(215))
        };

    private static Pid<Temperature> CreateCatalystTemperature(byte id, string name)
        => new(id, name, 2, d => DecodeHighTemperature(d.UInt16(0)))
        {
            Range = new(Temperature.FromCelsius(-40), Temperature.FromCelsius(6513.5))
        };

    private static Pid<Distance> CreateDistance(byte id, string name)
        => new(id, name, 2, d => Distance.FromKilometers(d.UInt16(0)))
        {
            Range = new(Distance.FromKilometers(0), Distance.FromKilometers(65535))
        };

    private static Pid<TimeSpan> CreateRunTime(byte id, string name)
        => new(id, name, 2, d => TimeSpan.FromMinutes((long)d.UInt16(0)))
        {
            Range = new(TimeSpan.Zero, TimeSpan.FromMinutes(65535L))
        };

    // The byte of the second bank is only sent by cars that have it, so the length differs.
    private static Pid<FuelTrimBanks1And3> CreateFuelTrimBanks1And3(byte id, string name)
        => new(id, name, null, d => new FuelTrimBanks1And3(DecodeSignedPercentage(d[0]), d.Length > 1 ? DecodeSignedPercentage(d[1]) : null));

    private static Pid<FuelTrimBanks2And4> CreateFuelTrimBanks2And4(byte id, string name)
        => new(id, name, null, d => new FuelTrimBanks2And4(DecodeSignedPercentage(d[0]), d.Length > 1 ? DecodeSignedPercentage(d[1]) : null));

    private static Pid<OxygenSensorVoltage> CreateOxygenSensorVoltage(byte id, string name)
        => new(id, name, 2, d => new OxygenSensorVoltage(Voltage.FromVolts(d[0] / 200.0), d[1] == 0xFF ? null : DecodeSignedPercentage(d[1])));

    private static Pid<WideRangeOxygenSensorVoltage> CreateWideRangeOxygenSensorVoltage(byte id, string name)
        => new(id, name, 4, (d, scale) =>
        {
            double voltage = scale.Sensors.OxygenSensorVoltage is Voltage maximum ? d.UInt16(2) * maximum.Volts / 65535 : d.UInt16(2) * 8 / 65536.0;
            return new WideRangeOxygenSensorVoltage(DecodeLambda(d.UInt16(0), scale), Voltage.FromVolts(voltage));
        });

    private static Pid<WideRangeOxygenSensorCurrent> CreateWideRangeOxygenSensorCurrent(byte id, string name)
        => new(id, name, 4, (d, scale) =>
        {
            // 0x8000 is always zero.
            double maximum = scale.Sensors.OxygenSensorCurrent?.Milliamperes ?? 128;
            return new WideRangeOxygenSensorCurrent(DecodeLambda(d.UInt16(0), scale), Current.FromMilliamperes((d.UInt16(2) - 32768) * maximum / 32768));
        });

    private static Percentage DecodePercentage(byte value) => Percentage.FromPercent(value * 100 / 255.0);

    private static Percentage DecodeSignedPercentage(byte value) => Percentage.FromPercent((value / 1.28) - 100);

    private static Percentage DecodePercentTorque(byte value) => Percentage.FromPercent(value - 125);

    private static Temperature DecodeTemperature(byte value) => Temperature.FromCelsius(value - 40);

    private static Temperature DecodeHighTemperature(ushort value) => Temperature.FromCelsius((value / 10.0) - 40);

    private static double DecodeLambda(ushort value) => value * 2 / 65536.0;

    private static double DecodeLambda(ushort value, SensorScale scale) => scale.Sensors.Lambda is double maximum ? value * maximum / 65535.0 : DecodeLambda(value);

    private static MonitorStatus DecodeMonitorStatus(ObdData data)
    {
        bool compressionIgnition = data.Bit(1, 3);
        ReadinessTests supported = DecodeReadinessTests(data[1], data[2], compressionIgnition);

        // Some cars also report tests as incomplete that they don't support.
        ReadinessTests incomplete = DecodeReadinessTests(data[1] >> 4, data[3], compressionIgnition) & supported;

        return new MonitorStatus(data.Bit(0, 7), data[0] & 0x7F, compressionIgnition, supported, incomplete);
    }

    private static DriveCycleMonitorStatus DecodeDriveCycleMonitorStatus(ObdData data)
    {
        // The first byte is reserved. A test can be disabled before it was completed, so the incomplete ones are not limited to the enabled ones.
        bool compressionIgnition = data.Bit(1, 3);
        return new DriveCycleMonitorStatus(compressionIgnition, DecodeReadinessTests(data[1], data[2], compressionIgnition), DecodeReadinessTests(data[1] >> 4, data[3], compressionIgnition));
    }

    // The common tests are the lowest three bits of their byte. The meaning of the other byte depends on the engine, except for the EGR.
    private static ReadinessTests DecodeReadinessTests(int common, int specific, bool compressionIgnition)
    {
        ReadinessTests tests = ReadinessTests.None;

        Add(common, 0, ReadinessTests.Misfire);
        Add(common, 1, ReadinessTests.FuelSystem);
        Add(common, 2, ReadinessTests.Components);
        Add(specific, 7, ReadinessTests.Egr);

        if (compressionIgnition)
        {
            Add(specific, 0, ReadinessTests.NmhcCatalyst);
            Add(specific, 1, ReadinessTests.NoxAftertreatment);
            Add(specific, 3, ReadinessTests.BoostPressure);
            Add(specific, 5, ReadinessTests.ExhaustGasSensor);
            Add(specific, 6, ReadinessTests.DieselParticulateFilter);
        }
        else
        {
            Add(specific, 0, ReadinessTests.Catalyst);
            Add(specific, 1, ReadinessTests.HeatedCatalyst);
            Add(specific, 2, ReadinessTests.EvaporativeSystem);
            Add(specific, 3, ReadinessTests.SecondaryAirSystem);
            Add(specific, 4, ReadinessTests.GasolineParticulateFilter);
            Add(specific, 5, ReadinessTests.OxygenSensor);
            Add(specific, 6, ReadinessTests.OxygenSensorHeater);
        }

        return tests;

        void Add(int value, int bit, ReadinessTests test)
        {
            if ((value & (1 << bit)) != 0)
                tests |= test;
        }
    }

    // The first byte tells which of the values the car supports. The methods starting with Read return null for the others.

    private static Percentage? ReadPercentage(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? DecodePercentage(data[index]) : null;

    private static Temperature? ReadTemperature(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? DecodeTemperature(data[index]) : null;

    private static Temperature? ReadHighTemperature(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? DecodeHighTemperature(data.UInt16(index)) : null;

    private static Pressure? ReadIntakePressure(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? Pressure.FromKilopascals(data.UInt16(index) / 32.0) : null;

    private static TimeSpan? ReadSeconds(ObdData data, int supportBit, int index)
        => data.Bit(0, supportBit) ? TimeSpan.FromSeconds((long)data.UInt32(index)) : null;

    #endregion
}